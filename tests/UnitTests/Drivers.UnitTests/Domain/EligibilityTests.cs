using Drivers.Domain.Affiliations;
using Drivers.Domain.Drivers;
using Drivers.Domain.Eligibility;
using Drivers.Domain.LicenseClasses;
using static Drivers.Domain.Eligibility.DriverEligibilityReasonCodes;
using static Drivers.UnitTests.Support.DriverBuilder;

namespace Drivers.UnitTests.Domain;

public sealed class EligibilityTests
{
    private static readonly Guid Org = Guid.CreateVersion7();

    private static DriverEligibilityAssessment Evaluate(Driver driver, VehicleProfile? vehicle = null, OrganizationFacts? organization = null, bool accountActive = true, DateTimeOffset? at = null) =>
        DriverEligibilityPolicy.Evaluate(driver, new DriverEligibilityFacts(accountActive, organization, vehicle), Classes, at ?? Now);

    private static string[] Codes(DriverEligibilityAssessment assessment) => assessment.Reasons.Select(r => r.Code).ToArray();

    private static OrganizationFacts OrgFacts(bool active = true, bool membership = true) => new(Org, active, membership);

    [Fact]
    public void A_verified_valid_licence_covering_the_vehicle_makes_the_driver_eligible()
    {
        var driver = DriverWith("C");
        driver.Affiliate(Org, AffiliationType.Employee, Today, driver.UserId, Now);

        var assessment = Evaluate(driver, Truck(15_000m), OrgFacts());
        Assert.Equal(DriverEligibilityOutcome.Eligible, assessment.Outcome);
        Assert.Empty(assessment.Reasons);
    }

    [Fact]
    public void Without_a_verified_licence_the_driver_is_ineligible_and_pending_records_are_only_context()
    {
        var driver = NewDriver();
        Assert.Equal([NoVerifiedLicense], Codes(Evaluate(driver)));

        var draft = Draft(driver);
        driver.SubmitLicense(draft.Id, Now);
        var assessment = Evaluate(driver, Truck());
        Assert.Equal(DriverEligibilityOutcome.Ineligible, assessment.Outcome);
        Assert.Equal([NoVerifiedLicense, LicensePendingVerification], Codes(assessment));
    }

    [Fact]
    public void An_expired_licence_blocks_even_when_a_renewal_is_pending()
    {
        var driver = NewDriver();
        Verified(driver, expiresOn: Today.AddDays(5));
        var renewal = Draft(driver, issuedOn: Today, expiresOn: Today.AddYears(10));
        driver.SubmitLicense(renewal.Id, Now);

        var assessment = Evaluate(driver, at: Now.AddDays(6));
        Assert.Equal(DriverEligibilityOutcome.Ineligible, assessment.Outcome);
        Assert.Equal([LicenseExpired, LicensePendingVerification], Codes(assessment));
    }

    [Fact]
    public void Driver_and_account_status_block()
    {
        var driver = DriverWith();
        driver.Deactivate(Now);
        Assert.Equal([DriverNotActive, AccountInactive], Codes(Evaluate(driver, accountActive: false)));
    }

    [Theory]
    [InlineData("B", 15_000, LicenseClassInsufficient)]
    [InlineData("C1", 7_501, LicenseClassInsufficient)]
    public void The_licence_class_must_cover_the_gross_weight(string classCode, int grossWeight, string expected)
    {
        Assert.Equal([expected], Codes(Evaluate(DriverWith(classCode), Truck(grossWeight))));
    }

    [Fact]
    public void Trailers_and_tractors_need_a_trailer_class()
    {
        var driver = DriverWith("C");
        Assert.Equal([LicenseClassNoTrailer], Codes(Evaluate(driver, Tractor())));
        Assert.Equal([LicenseClassNoTrailer], Codes(Evaluate(driver, WithTrailer(12_000m, 5_000m))));

        var review = Evaluate(driver, WithTrailer(12_000m, null));
        Assert.Equal(DriverEligibilityOutcome.NeedsReview, review.Outcome);
        Assert.Equal([TrailerWeightUnknown], Codes(review));

        Verified(driver, "CE", number: "790123456700");
        Assert.Equal(DriverEligibilityOutcome.Eligible, Evaluate(driver, Tractor()).Outcome);
    }

    [Fact]
    public void Any_one_valid_class_is_enough_and_a_trailer_cannot_be_driven()
    {
        var driver = DriverWith("B");
        Verified(driver, "C", number: "790123456700");
        Assert.Equal(DriverEligibilityOutcome.Eligible, Evaluate(driver, Truck(20_000m)).Outcome);
        Assert.Equal([VehicleNotDrivable], Codes(Evaluate(driver, new VehicleProfile("TRAILER", 30_000m, false, null, null))));
    }

    [Fact]
    public void An_inactive_class_still_counts_but_needs_review()
    {
        var driver = DriverWith("C");
        var retiredC = LicenseClass.Create(Class("C").Id, "C", "Retired C", LicenseRegime.Current, null, 750m, false, isActive: false);
        var classes = new Dictionary<Guid, LicenseClass>(Classes) { [retiredC.Id] = retiredC };

        var assessment = DriverEligibilityPolicy.Evaluate(driver, new DriverEligibilityFacts(true, null, Truck()), classes, Now);
        Assert.Equal(DriverEligibilityOutcome.NeedsReview, assessment.Outcome);
        Assert.Equal([LicenseClassInactive], Codes(assessment));
    }

    [Fact]
    public void The_organization_relationship_is_checked()
    {
        var driver = DriverWith();
        Assert.Equal([NotAffiliatedWithOrganization, OrganizationNotActive], Codes(Evaluate(driver, organization: OrgFacts(active: false))));

        var affiliation = driver.Affiliate(Org, AffiliationType.Employee, Today.AddDays(3), driver.UserId, Now);
        Assert.Equal([AffiliationNotStarted], Codes(Evaluate(driver, organization: OrgFacts())));
        Assert.Equal(DriverEligibilityOutcome.Eligible, Evaluate(driver, organization: OrgFacts(), at: Now.AddDays(3)).Outcome);

        // Removed from the organization (or lost the DRIVER role) while the affiliation is still open.
        Assert.Equal([DriverMembershipInactive], Codes(Evaluate(driver, organization: OrgFacts(membership: false), at: Now.AddDays(3))));

        driver.SuspendAffiliation(affiliation.Id, "Review.", driver.UserId, Now);
        Assert.Equal([AffiliationSuspended], Codes(Evaluate(driver, organization: OrgFacts(), at: Now.AddDays(3))));

        driver.TerminateAffiliation(affiliation.Id, "Left.", driver.UserId, Now);
        Assert.Equal([NotAffiliatedWithOrganization], Codes(Evaluate(driver, organization: OrgFacts(), at: Now.AddDays(3))));
    }
}
