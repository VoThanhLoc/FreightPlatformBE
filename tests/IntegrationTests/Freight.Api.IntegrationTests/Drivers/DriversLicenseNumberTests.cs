using Drivers.Domain.Licenses;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using Microsoft.EntityFrameworkCore;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Drivers;

/// <summary>
/// Real SQL Server: licence-number ownership across drivers. Drafts reserve nothing; a number pending or verified for one
/// driver cannot be submitted by another; verification re-checks against other drivers' verified records under the
/// licence-number lock, so of two concurrent verifications of one number only one succeeds.
/// </summary>
public sealed class DriversLicenseNumberTests(DriversDatabaseFixture db) : IClassFixture<DriversDatabaseFixture>
{
    [SqlServerFact]
    public async Task Drafts_of_different_drivers_with_the_same_licence_are_accepted()
    {
        var number = DriversDatabaseFixture.NewLicenseNumber();
        var issuedOn = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-1);
        var (first, firstId) = await NewDriverAsync();
        var (second, secondId) = await NewDriverAsync();

        await db.AddDraftLicenseAsync(first, firstId, number, issuedOn: issuedOn);
        await db.AddDraftLicenseAsync(second, secondId, number, issuedOn: issuedOn);

        Assert.Equal(["2"], await db.QueryAsync("SELECT COUNT(*) FROM [drivers].[DriverLicenses] WHERE LicenseNumber = @n AND Status = 'DRAFT'", ("@n", number)));
    }

    [SqlServerFact]
    public async Task A_number_pending_for_another_driver_cannot_be_submitted()
    {
        var number = DriversDatabaseFixture.NewLicenseNumber();
        var (first, firstId) = await NewDriverAsync();
        var (second, secondId) = await NewDriverAsync();
        var firstLicense = await db.AddDraftLicenseAsync(first, firstId, number);
        var secondLicense = await db.AddDraftLicenseAsync(second, secondId, number);

        await db.SendOkAsync(HttpMethod.Post, $"/api/drivers/{firstId}/licenses/{firstLicense}/submit", first);
        var refused = await db.SendAsync(HttpMethod.Post, $"/api/drivers/{secondId}/licenses/{secondLicense}/submit", second);

        Assert.Equal(409, (int)refused.StatusCode);
        Assert.Equal("License.NumberInUse", await ErrorCodeAsync(refused));
        Assert.Equal(["DRAFT"], await StatusAsync(secondLicense));
    }

    [SqlServerFact]
    public async Task Concurrent_submissions_of_one_number_by_different_drivers_leave_one_pending()
    {
        for (var round = 0; round < 10; round++)
        {
            var number = DriversDatabaseFixture.NewLicenseNumber();
            var (first, firstId) = await NewDriverAsync();
            var (second, secondId) = await NewDriverAsync();
            var firstLicense = await db.AddDraftLicenseAsync(first, firstId, number);
            var secondLicense = await db.AddDraftLicenseAsync(second, secondId, number);

            var responses = await Task.WhenAll(
                db.SendAsync(HttpMethod.Post, $"/api/drivers/{firstId}/licenses/{firstLicense}/submit", first),
                db.SendAsync(HttpMethod.Post, $"/api/drivers/{secondId}/licenses/{secondLicense}/submit", second));

            Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 200));
            Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 409));
            Assert.Equal(["1"], await db.QueryAsync("SELECT COUNT(*) FROM [drivers].[DriverLicenses] WHERE LicenseNumber = @n AND Status = 'PENDING_VERIFICATION'", ("@n", number)));
        }
    }

    [SqlServerFact]
    public async Task A_driver_reuses_their_own_number_across_classes_and_renewals()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var number = DriversDatabaseFixture.NewLicenseNumber();
        var (user, driverId) = await NewDriverAsync();

        var classC = await db.AddVerifiedLicenseAsync(user, driverId, admin, "C", number);
        await db.AddVerifiedLicenseAsync(user, driverId, admin, "CE", number);
        var renewal = await db.AddDraftLicenseAsync(user, driverId, number, "C", DateOnly.FromDateTime(DateTime.UtcNow));
        await db.SendOkAsync(HttpMethod.Post, $"/api/drivers/{driverId}/licenses/{renewal}/submit", user);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/driver-verifications/drivers/{driverId}/licenses/{renewal}/verify", admin);

        Assert.Equal(["SUPERSEDED"], await StatusAsync(classC));
        Assert.Equal(["2"], await db.QueryAsync("SELECT COUNT(*) FROM [drivers].[DriverLicenses] WHERE DriverId = @d AND Status = 'VERIFIED'", ("@d", driverId)));
    }

    [SqlServerFact]
    public async Task Verification_is_refused_when_another_driver_is_verified_for_the_number()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var number = DriversDatabaseFixture.NewLicenseNumber();
        var (holder, holderId) = await NewDriverAsync();
        var (other, otherId) = await NewDriverAsync();
        await db.AddVerifiedLicenseAsync(holder, holderId, admin, "C", number);
        var claim = await db.AddDraftLicenseAsync(other, otherId, number);
        Assert.Equal(1, await db.ForcePendingAsync(claim));

        var refused = await db.SendAsync(HttpMethod.Post, $"/api/platform/driver-verifications/drivers/{otherId}/licenses/{claim}/verify", admin);

        Assert.Equal(409, (int)refused.StatusCode);
        Assert.Equal("License.NumberVerifiedForAnotherDriver", await ErrorCodeAsync(refused));
        Assert.Equal(["PENDING_VERIFICATION"], await StatusAsync(claim));
        Assert.Equal(["0"], await AuditCountAsync(otherId, "LICENSE_VERIFIED"));
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/driver-verifications/drivers/{otherId}/licenses/{claim}/reject", admin, new { reason = "Number belongs to another driver." });
    }

    [SqlServerFact]
    public async Task Verification_held_before_commit_loses_to_a_concurrent_verification_of_the_number_and_a_retry_gets_the_conflict()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var secondAdmin = await db.SignUpPlatformAdminAsync();
        var (_, firstId, firstLicense, _, secondId, secondLicense) = await TwoPendingClaimsAsync();
        var hold = db.Gate.HoldNext(context => context.ChangeTracker.Entries<DriverLicense>()
            .Any(e => e.State == EntityState.Modified && e.Entity.Id == firstLicense && e.Entity.Status == LicenseStatus.Verified));

        var verifying = db.SendGatedAsync(HttpMethod.Post, $"/api/platform/driver-verifications/drivers/{firstId}/licenses/{firstLicense}/verify", admin);
        await hold.Reached;
        var rival = await db.SendGatedAsync(HttpMethod.Post, $"/api/platform/driver-verifications/drivers/{secondId}/licenses/{secondLicense}/verify", secondAdmin);
        hold.Release();
        var held = await verifying;

        Assert.Equal(200, (int)rival.StatusCode);
        Assert.Equal(409, (int)held.StatusCode);
        Assert.Equal("Driver.ConcurrentModification", await ErrorCodeAsync(held));
        Assert.Equal(["PENDING_VERIFICATION"], await StatusAsync(firstLicense));
        Assert.Equal(["0"], await AuditCountAsync(firstId, "LICENSE_VERIFIED"));
        Assert.Equal(["0"], await db.QueryAsync("SELECT COUNT(*) FROM [drivers].[LicenseExpiryReminders] WHERE LicenseId = @l", ("@l", firstLicense)));

        // Retrying sees the committed rival and gets the ownership conflict; the reviewer then rejects the losing claim.
        var retried = await db.SendAsync(HttpMethod.Post, $"/api/platform/driver-verifications/drivers/{firstId}/licenses/{firstLicense}/verify", admin);
        Assert.Equal(409, (int)retried.StatusCode);
        Assert.Equal("License.NumberVerifiedForAnotherDriver", await ErrorCodeAsync(retried));
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/driver-verifications/drivers/{firstId}/licenses/{firstLicense}/reject", admin, new { reason = "Number belongs to another driver." });
        Assert.Equal(["REJECTED"], await StatusAsync(firstLicense));
        Assert.Equal(["VERIFIED"], await StatusAsync(secondLicense));
    }

    [SqlServerFact]
    public async Task Concurrent_verifications_of_one_number_for_different_drivers_verify_at_most_one()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var secondAdmin = await db.SignUpPlatformAdminAsync();
        for (var round = 0; round < 10; round++)
        {
            var (_, firstId, firstLicense, _, secondId, secondLicense) = await TwoPendingClaimsAsync();

            var responses = await Task.WhenAll(
                db.SendAsync(HttpMethod.Post, $"/api/platform/driver-verifications/drivers/{firstId}/licenses/{firstLicense}/verify", admin),
                db.SendAsync(HttpMethod.Post, $"/api/platform/driver-verifications/drivers/{secondId}/licenses/{secondLicense}/verify", secondAdmin));

            Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 200));
            Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 409));
            Assert.Equal(["1"], await db.QueryAsync(
                "SELECT COUNT(*) FROM [drivers].[DriverLicenses] WHERE Id IN (@a, @b) AND Status = 'VERIFIED'", ("@a", firstLicense), ("@b", secondLicense)));
        }
    }

    /// <summary>Two drivers with a pending record of the same number (the second forced past the submission check).</summary>
    private async Task<(TestUser First, Guid FirstId, Guid FirstLicense, TestUser Second, Guid SecondId, Guid SecondLicense)> TwoPendingClaimsAsync()
    {
        var number = DriversDatabaseFixture.NewLicenseNumber();
        var (first, firstId) = await NewDriverAsync();
        var (second, secondId) = await NewDriverAsync();
        var firstLicense = await db.AddDraftLicenseAsync(first, firstId, number);
        var secondLicense = await db.AddDraftLicenseAsync(second, secondId, number);
        await db.SendOkAsync(HttpMethod.Post, $"/api/drivers/{firstId}/licenses/{firstLicense}/submit", first);
        Assert.Equal(1, await db.ForcePendingAsync(secondLicense));
        return (first, firstId, firstLicense, second, secondId, secondLicense);
    }

    private async Task<(TestUser User, Guid DriverId)> NewDriverAsync()
    {
        var user = await db.SignUpAsync();
        return (user, await db.CreateDriverAsync(user));
    }

    private Task<List<string>> StatusAsync(Guid licenseId) =>
        db.QueryAsync("SELECT Status FROM [drivers].[DriverLicenses] WHERE Id = @l", ("@l", licenseId));

    private Task<List<string>> AuditCountAsync(Guid driverId, string action) => db.QueryAsync(
        "SELECT COUNT(*) FROM [drivers].[DriverAuditEntries] WHERE DriverId = @d AND Action = @a", ("@d", driverId), ("@a", action));
}
