using BuildingBlocks.Domain;
using Drivers.Domain.Drivers;
using static Drivers.UnitTests.Support.DriverBuilder;

namespace Drivers.UnitTests.Domain;

public sealed class DriverTests
{
    [Fact]
    public void Registration_creates_an_active_profile_with_a_generated_code()
    {
        var userId = Guid.CreateVersion7();
        var driver = Driver.Register(userId, 2010, "  Da   Nang ", Now);

        Assert.Equal(userId, driver.UserId);
        Assert.Equal(DriverStatus.Active, driver.Status);
        Assert.Matches("^DRV-[0-9A-F]{12}$", driver.DriverCode);
        Assert.Equal("Da Nang", driver.HomeBase);
        Assert.Equal(2010, driver.ProfessionalSinceYear);
        Assert.Empty(driver.Licenses);
        Assert.Empty(driver.Affiliations);
    }

    [Theory]
    [InlineData(1949)]
    [InlineData(2027)]
    public void Professional_year_must_be_plausible(int year)
    {
        Assert.Equal("Driver.ProfessionalSinceInvalid", Assert.Throws<DomainException>(() => Driver.Register(Guid.CreateVersion7(), year, null, Now)).Code);
    }

    [Fact]
    public void Profile_text_is_validated_and_a_user_is_required()
    {
        Assert.Equal("Driver.HomeBaseInvalid", Assert.Throws<DomainException>(() => Driver.Register(Guid.CreateVersion7(), null, new string('x', 101), Now)).Code);
        Assert.Equal("Driver.UserRequired", Assert.Throws<DomainException>(() => Driver.Register(Guid.Empty, null, null, Now)).Code);
    }

    [Fact]
    public void Status_transitions_follow_the_lifecycle()
    {
        var driver = NewDriver();
        driver.Deactivate(Now);
        Assert.Equal(DriverStatus.Inactive, driver.Status);
        Assert.Equal("Driver.NotActive", Assert.Throws<DomainException>(() => driver.Deactivate(Now)).Code);
        driver.Reactivate(Now);
        Assert.Equal(DriverStatus.Active, driver.Status);

        Assert.Equal("Driver.ReasonInvalid", Assert.Throws<DomainException>(() => driver.Suspend(" ", Now)).Code);
        driver.Suspend("Forged licence record.", Now);
        Assert.Equal(DriverStatus.Suspended, driver.Status);
        Assert.Equal("Driver.NotInactive", Assert.Throws<DomainException>(() => driver.Reactivate(Now)).Code);
        driver.Reinstate(Now);
        Assert.Equal(DriverStatus.Active, driver.Status);
        Assert.Null(driver.StatusReason);
    }

    [Fact]
    public void A_suspended_driver_accepts_no_changes_of_their_own()
    {
        var driver = NewDriver();
        driver.Suspend("Under investigation.", Now);

        Assert.Equal("Driver.Suspended", Assert.Throws<DomainException>(() => driver.UpdateProfile(2012, null, Now)).Code);
        Assert.Equal("Driver.Suspended", Assert.Throws<DomainException>(() => Draft(driver)).Code);
        Assert.Equal("Driver.Suspended", Assert.Throws<DomainException>(() => driver.Affiliate(Guid.CreateVersion7(), Drivers.Domain.Affiliations.AffiliationType.Employee, Today, driver.UserId, Now)).Code);
    }
}
