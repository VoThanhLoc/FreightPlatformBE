using Drivers.Application.Licenses;
using Drivers.Domain.Common;
using Drivers.Domain.Drivers;
using Drivers.Domain.Licenses;
using Drivers.UnitTests.Support;

namespace Drivers.UnitTests.Application;

/// <summary>
/// Licence-number ownership across drivers: drafts reserve nothing, submitting is refused while another driver has the
/// number pending or verified, verifying re-checks against other drivers' verified records. The concurrent cases run
/// against SQL Server in the integration tests.
/// </summary>
public sealed class LicenseNumberOwnershipTests
{
    private const string Number = "790000111222";

    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Drafts_of_different_drivers_may_carry_the_same_number()
    {
        var h = new DriversTestHarness();
        var first = await h.NewDriverAsync();
        var second = await h.NewDriverAsync();

        await AddDraftAsync(h, first, Number);
        await AddDraftAsync(h, second, Number);

        Assert.Equal(2, h.Store.Drivers.SelectMany(d => d.Licenses).Count(l => l.LicenseNumber == Number && l.Status == LicenseStatus.Draft));
    }

    [Fact]
    public async Task A_verified_number_of_another_driver_does_not_block_a_draft_but_blocks_its_submission()
    {
        var h = new DriversTestHarness();
        var holder = await h.NewVerifiedDriverAsync("C");
        var number = holder.Licenses.Single().LicenseNumber;
        var other = await h.NewDriverAsync();

        var draft = await AddDraftAsync(h, other, number);
        var submitted = await h.Licenses().SubmitAsync(other.Id, draft, None);

        Assert.Equal("License.NumberInUse", submitted.Error?.Code);
        Assert.Equal(LicenseStatus.Draft, other.Licenses.Single().Status);
    }

    [Fact]
    public async Task A_pending_number_of_another_driver_blocks_submission()
    {
        var h = new DriversTestHarness();
        var first = await h.NewDriverAsync();
        var second = await h.NewDriverAsync();
        var firstDraft = await AddDraftAsync(h, first, Number);
        var secondDraft = await AddDraftAsync(h, second, Number);

        h.SignIn(first.UserId);
        Assert.True((await h.Licenses().SubmitAsync(first.Id, firstDraft, None)).IsSuccess);
        h.SignIn(second.UserId);
        Assert.Equal("License.NumberInUse", (await h.Licenses().SubmitAsync(second.Id, secondDraft, None)).Error?.Code);

        // Once the reviewer rejects the first claim, the number is free again.
        h.SignInNewUser();
        Assert.True((await h.Verification().RejectLicenseAsync(first.Id, firstDraft, "Not the holder.", None)).IsSuccess);
        h.SignIn(second.UserId);
        Assert.True((await h.Licenses().SubmitAsync(second.Id, secondDraft, None)).IsSuccess);
    }

    [Fact]
    public async Task Verification_rechecks_ownership_and_another_drivers_pending_record_does_not_block_it()
    {
        var h = new DriversTestHarness();
        var first = await h.NewDriverAsync();
        var second = await h.NewDriverAsync();
        var firstRecord = await AddDraftAsync(h, first, Number);
        var secondRecord = await AddDraftAsync(h, second, Number);

        // Two pending claims of one number (as data from before this rule, or a manual correction, could leave them).
        first.SubmitLicense(firstRecord, DriverBuilder.Now);
        second.SubmitLicense(secondRecord, DriverBuilder.Now);

        h.SignInNewUser();
        Assert.True((await h.Verification().VerifyLicenseAsync(first.Id, firstRecord, None)).IsSuccess);
        var refused = await h.Verification().VerifyLicenseAsync(second.Id, secondRecord, None);

        Assert.Equal("License.NumberVerifiedForAnotherDriver", refused.Error?.Code);
        Assert.Equal(LicenseStatus.PendingVerification, second.Licenses.Single().Status);
        Assert.True((await h.Verification().RejectLicenseAsync(second.Id, secondRecord, "Number belongs to another driver.", None)).IsSuccess);
    }

    [Fact]
    public async Task A_driver_reuses_their_own_number_across_classes_and_renewals()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewDriverAsync();
        h.SignIn(driver.UserId);
        var classC = await AddDraftAsync(h, driver, Number, "C");
        var classCe = await AddDraftAsync(h, driver, Number, "CE");
        await SubmitAndVerifyAsync(h, driver, classC);
        await SubmitAndVerifyAsync(h, driver, classCe);

        var renewal = await AddDraftAsync(h, driver, Number, "C", DriverBuilder.Today);
        await SubmitAndVerifyAsync(h, driver, renewal);

        Assert.Equal(LicenseStatus.Superseded, driver.FindLicenseOrNull(classC)?.Status);
        Assert.Equal(2, driver.Licenses.Count(l => l.Status == LicenseStatus.Verified));
    }

    [Fact]
    public async Task Submission_and_verification_take_the_licence_number_lock_keyed_by_a_hash()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewDriverAsync();
        var record = await AddDraftAsync(h, driver, Number);
        Assert.Empty(h.Store.Locks);

        await SubmitAndVerifyAsync(h, driver, record);

        var licenseLock = Assert.Single(h.Store.Locks);
        Assert.Equal(ConcurrencyLockScope.LicenseNumber, licenseLock.Scope);
        Assert.Equal(ConcurrencyLock.LicenseNumberScopeId(Number), licenseLock.ScopeId);
        Assert.DoesNotContain(Number, licenseLock.ScopeId.ToString("N"), StringComparison.Ordinal);
    }

    private static async Task<Guid> AddDraftAsync(DriversTestHarness h, Driver driver, string number, string classCode = "C", DateOnly? issuedOn = null)
    {
        h.SignIn(driver.UserId);
        var added = await h.Licenses().AddAsync(
            new AddLicenseCommand(driver.Id, classCode, number, issuedOn ?? DriverBuilder.Today.AddYears(-2), DriverBuilder.Today.AddYears(3), null, null), None);
        Assert.True(added.IsSuccess, added.Error?.Code);
        return added.Value.Id;
    }

    private static async Task SubmitAndVerifyAsync(DriversTestHarness h, Driver driver, Guid licenseId)
    {
        h.SignIn(driver.UserId);
        var submitted = await h.Licenses().SubmitAsync(driver.Id, licenseId, None);
        Assert.True(submitted.IsSuccess, submitted.Error?.Code);
        h.SignInNewUser();
        var verified = await h.Verification().VerifyLicenseAsync(driver.Id, licenseId, None);
        Assert.True(verified.IsSuccess, verified.Error?.Code);
    }
}
