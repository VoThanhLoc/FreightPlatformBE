using BuildingBlocks.Domain;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Licenses;
using static Drivers.UnitTests.Support.DriverBuilder;

namespace Drivers.UnitTests.Domain;

public sealed class LicenseTests
{
    [Theory]
    [InlineData("79 0123-456.789", "790123456789")]
    [InlineData("ab123456", "AB123456")]
    public void Licence_numbers_are_normalized(string input, string expected)
    {
        Assert.True(LicenseNumber.TryNormalize(input, out var normalized, out _));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("12345")]
    [InlineData("ABCDEFGH")]
    [InlineData("123456789012345678901")]
    [InlineData("12345678/9")]
    [InlineData("１２３４５６７")]
    public void Invalid_licence_numbers_are_rejected(string? input)
    {
        Assert.False(LicenseNumber.TryNormalize(input, out _, out var failure));
        Assert.Equal("License.NumberInvalid", failure!.Code);
    }

    [Fact]
    public void Masking_keeps_only_the_last_four_characters()
    {
        Assert.Equal("••••••••6789", LicenseNumber.Mask("790123456789"));
        Assert.Equal("••••", LicenseNumber.Mask("1234"));
    }

    [Fact]
    public void A_new_licence_is_a_draft_with_its_details()
    {
        var driver = NewDriver();
        var license = Draft(driver, "CE", issuedOn: Today.AddYears(-1), expiresOn: Today.AddYears(4));

        Assert.Equal(LicenseStatus.Draft, license.Status);
        Assert.Equal(Class("CE").Id, license.LicenseClassId);
        Assert.Equal("790123456789", license.LicenseNumber);
        Assert.False(license.IsValidOn(Today));
    }

    [Fact]
    public void Dates_and_class_are_validated()
    {
        var driver = NewDriver();
        var c = Class("C");
        DomainException Add(DateOnly issued, DateOnly? expires, LicenseClass? licenseClass = null) =>
            Assert.Throws<DomainException>(() => driver.AddLicense(licenseClass ?? c, "790123456789", issued, expires, null, null, Now));

        Assert.Equal("License.IssuedInFuture", Add(Today.AddDays(1), Today.AddYears(5)).Code);
        Assert.Equal("License.ExpiryRequired", Add(Today.AddYears(-1), null).Code);
        Assert.Equal("License.DatesInvalid", Add(Today.AddYears(-1), Today.AddYears(-1)).Code);
        Assert.Equal("License.AlreadyExpired", Add(Today.AddYears(-5), Today.AddDays(-1)).Code);

        var noExpiry = LicenseClass.Create(Guid.CreateVersion7(), "X", "Lifetime", LicenseRegime.Current, null, null, false, hasExpiry: false);
        Assert.Equal("License.ExpiryNotApplicable", Add(Today.AddYears(-1), Today.AddYears(1), noExpiry).Code);
        var inactive = LicenseClass.Create(Guid.CreateVersion7(), "Y", "Retired", LicenseRegime.Legacy, null, null, false, isActive: false);
        Assert.Equal("License.ClassInactive", Add(Today.AddYears(-1), Today.AddYears(1), inactive).Code);
    }

    [Fact]
    public void A_licence_expiring_today_can_still_be_recorded_and_is_valid_through_its_last_day()
    {
        var driver = NewDriver();
        var license = Verified(driver, expiresOn: Today);

        Assert.True(license.IsValidOn(Today));
        Assert.False(license.IsValidOn(Today.AddDays(1)));
        Assert.Equal(new DateTimeOffset(Today.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), license.ExpiresAt);
    }

    [Fact]
    public void The_same_licence_cannot_be_recorded_twice_while_on_record()
    {
        var driver = NewDriver();
        var first = Draft(driver, issuedOn: Today.AddYears(-1));
        Assert.Equal("License.Duplicate", Assert.Throws<DomainException>(() => Draft(driver, issuedOn: Today.AddYears(-1))).Code);

        driver.WithdrawLicense(first.Id, Now);
        Assert.Equal(LicenseStatus.Draft, Draft(driver, issuedOn: Today.AddYears(-1)).Status);
    }

    [Fact]
    public void Lifecycle_submit_verify_reject_and_withdraw()
    {
        var driver = NewDriver();
        var license = Draft(driver);
        Assert.Equal("License.NotAwaitingVerification", Assert.Throws<DomainException>(() => driver.VerifyLicense(license.Id, Reviewer, Now)).Code);

        driver.SubmitLicense(license.Id, Now);
        Assert.Equal(LicenseStatus.PendingVerification, license.Status);
        Assert.Equal(Now, license.SubmittedAt);
        Assert.Equal("License.NotDraft", Assert.Throws<DomainException>(() => driver.SubmitLicense(license.Id, Now)).Code);

        Assert.Equal("License.RejectionReasonInvalid", Assert.Throws<DomainException>(() => driver.RejectLicense(license.Id, Reviewer, "", Now)).Code);
        driver.RejectLicense(license.Id, Reviewer, "The scan does not match the number.", Now);
        Assert.Equal(LicenseStatus.Rejected, license.Status);
        Assert.Equal(Reviewer, license.VerifiedByUserId);
        Assert.Equal("License.CannotWithdraw", Assert.Throws<DomainException>(() => driver.WithdrawLicense(license.Id, Now)).Code);

        var second = Draft(driver, number: "790123456780");
        driver.SubmitLicense(second.Id, Now);
        driver.WithdrawLicense(second.Id, Now);
        Assert.Equal(LicenseStatus.Withdrawn, second.Status);
    }

    [Fact]
    public void Verifying_a_renewal_supersedes_the_previous_record_of_the_same_class_only()
    {
        var driver = NewDriver();
        var old = Verified(driver, "C", issuedOn: Today.AddYears(-5), expiresOn: Today.AddDays(20));
        var other = Verified(driver, "BE", number: "790123456700");
        var renewal = Verified(driver, "C", issuedOn: Today.AddDays(-1), expiresOn: Today.AddYears(5));

        Assert.Equal(LicenseStatus.Superseded, old.Status);
        Assert.Equal(Now, old.SupersededAt);
        Assert.Equal(LicenseStatus.Verified, renewal.Status);
        Assert.Equal(LicenseStatus.Verified, other.Status);
        Assert.Equal(new[] { other.Id, renewal.Id }.Order(), driver.ValidLicensesOn(Today).Select(l => l.Id).Order());
        Assert.Equal(3, driver.Licenses.Count);
    }

    [Fact]
    public void An_expired_licence_cannot_be_submitted_or_verified()
    {
        var driver = NewDriver();
        var license = Draft(driver, expiresOn: Today);
        var later = Now.AddDays(1);
        Assert.Equal("License.Expired", Assert.Throws<DomainException>(() => driver.SubmitLicense(license.Id, later)).Code);

        driver.SubmitLicense(license.Id, Now);
        Assert.Equal("License.Expired", Assert.Throws<DomainException>(() => driver.VerifyLicense(license.Id, Reviewer, later)).Code);
    }
}
