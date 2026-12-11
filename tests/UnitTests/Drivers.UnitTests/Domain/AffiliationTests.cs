using BuildingBlocks.Domain;
using Drivers.Domain.Affiliations;
using static Drivers.UnitTests.Support.DriverBuilder;

namespace Drivers.UnitTests.Domain;

public sealed class AffiliationTests
{
    private static readonly Guid Org = Guid.CreateVersion7();
    private static readonly Guid Admin = Guid.CreateVersion7();

    [Fact]
    public void A_driver_can_work_for_several_organizations_but_has_one_open_affiliation_per_organization()
    {
        var driver = NewDriver();
        var first = driver.Affiliate(Org, AffiliationType.Employee, Today, Admin, Now);
        var other = driver.Affiliate(Guid.CreateVersion7(), AffiliationType.Contractor, Today, Admin, Now);

        Assert.Equal(AffiliationStatus.Active, first.Status);
        Assert.Equal(AffiliationType.Contractor, other.AffiliationType);
        Assert.Equal("Affiliation.AlreadyExists", Assert.Throws<DomainException>(() => driver.Affiliate(Org, AffiliationType.Contractor, Today, Admin, Now)).Code);
        Assert.Same(first, driver.OpenAffiliationWith(Org));
    }

    [Fact]
    public void Suspension_reactivation_and_termination_keep_the_history()
    {
        var driver = NewDriver();
        var affiliation = driver.Affiliate(Org, AffiliationType.Employee, Today.AddDays(-30), Admin, Now);

        Assert.Equal("Affiliation.ReasonInvalid", Assert.Throws<DomainException>(() => driver.SuspendAffiliation(affiliation.Id, null, Admin, Now)).Code);
        driver.SuspendAffiliation(affiliation.Id, "Pending an incident review.", Admin, Now);
        Assert.Equal(AffiliationStatus.Suspended, affiliation.Status);
        Assert.False(affiliation.IsInEffectOn(Today));
        Assert.Equal("Affiliation.NotActive", Assert.Throws<DomainException>(() => driver.SuspendAffiliation(affiliation.Id, "Again.", Admin, Now)).Code);

        driver.ReactivateAffiliation(affiliation.Id, Admin, Now);
        Assert.True(affiliation.IsInEffectOn(Today));

        driver.TerminateAffiliation(affiliation.Id, "Contract ended.", driver.UserId, Now);
        Assert.Equal(AffiliationStatus.Terminated, affiliation.Status);
        Assert.Equal(Today, affiliation.EndDate);
        Assert.Equal(driver.UserId, affiliation.LastChangedByUserId);
        Assert.Equal("Affiliation.AlreadyTerminated", Assert.Throws<DomainException>(() => driver.TerminateAffiliation(affiliation.Id, "Again.", Admin, Now)).Code);

        var rehired = driver.Affiliate(Org, AffiliationType.Contractor, Today, Admin, Now);
        Assert.Equal(2, driver.Affiliations.Count);
        Assert.Same(rehired, driver.OpenAffiliationWith(Org));
    }

    [Fact]
    public void A_future_affiliation_is_not_in_effect_and_ends_on_its_start_date_when_terminated_early()
    {
        var driver = NewDriver();
        var affiliation = driver.Affiliate(Org, AffiliationType.Employee, Today.AddDays(10), Admin, Now);
        Assert.False(affiliation.IsInEffectOn(Today));
        Assert.Equal("Affiliation.StartTooFarAhead", Assert.Throws<DomainException>(() => driver.Affiliate(Guid.CreateVersion7(), AffiliationType.Employee, Today.AddYears(1).AddDays(1), Admin, Now)).Code);

        driver.TerminateAffiliation(affiliation.Id, "Offer withdrawn.", Admin, Now);
        Assert.Equal(Today.AddDays(10), affiliation.EndDate);
    }

    [Fact]
    public void A_suspended_driver_can_still_be_released_by_an_organization()
    {
        var driver = NewDriver();
        var affiliation = driver.Affiliate(Org, AffiliationType.Employee, Today, Admin, Now);
        driver.Suspend("Investigation.", Now);

        driver.TerminateAffiliation(affiliation.Id, "Released.", Admin, Now);
        Assert.Equal(AffiliationStatus.Terminated, affiliation.Status);
    }
}
