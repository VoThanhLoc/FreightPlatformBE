using Drivers.Domain.Common;
using Drivers.Domain.Drivers;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Licenses;
using static Drivers.Domain.Eligibility.DriverEligibilityReasonCodes;

namespace Drivers.Domain.Eligibility;

/// <summary>
/// Whether a driver may drive (for an organization, a given vehicle). A pure function of the driver aggregate, the facts
/// supplied by Identity, Organizations and Vehicles, the licence classes and the time, so every rule is unit tested.
/// Missing requirements always block; "pending" codes are review-level context added next to the blocking reason, never
/// instead of it (the same rule as vehicle eligibility). The vehicle's own eligibility (inspection, ownership, agreements)
/// is not part of this check: a caller combines both.
/// </summary>
public static class DriverEligibilityPolicy
{
    public static DriverEligibilityAssessment Evaluate(Driver driver, DriverEligibilityFacts facts, IReadOnlyDictionary<Guid, LicenseClass> licenseClasses, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(licenseClasses);

        var reasons = new List<DriverEligibilityReason>();
        void Block(string code, string message) => reasons.Add(new(code, DriverEligibilityReasonSeverity.Blocking, message));
        void Review(string code, string message) => reasons.Add(new(code, DriverEligibilityReasonSeverity.Review, message));
        var today = Text.UtcDate(now);

        if (driver.Status != DriverStatus.Active)
        {
            Block(DriverNotActive, "The driver is not active.");
        }

        if (!facts.AccountActive)
        {
            Block(AccountInactive, "The driver's user account is not active.");
        }

        if (facts.VehicleNotFound)
        {
            Block(VehicleNotFound, "The vehicle was not found.");
        }

        CheckLicenses(driver, facts.Vehicle, licenseClasses, today, Block, Review);
        if (facts.Organization is { } organization)
        {
            CheckOrganization(driver, organization, today, Block);
        }

        var outcome = reasons.Any(r => r.Severity == DriverEligibilityReasonSeverity.Blocking) ? DriverEligibilityOutcome.Ineligible
            : reasons.Count > 0 ? DriverEligibilityOutcome.NeedsReview
            : DriverEligibilityOutcome.Eligible;
        return new DriverEligibilityAssessment(outcome, reasons);
    }

    private static void CheckLicenses(Driver driver, VehicleProfile? vehicle, IReadOnlyDictionary<Guid, LicenseClass> classes, DateOnly today, Action<string, string> block, Action<string, string> review)
    {
        var valid = driver.ValidLicensesOn(today);
        if (valid.Count == 0)
        {
            if (driver.Licenses.Any(l => l.IsVerified && l.IsExpiredOn(today)))
            {
                block(LicenseExpired, "The driver's verified licence has expired.");
            }
            else
            {
                block(NoVerifiedLicense, "The driver has no verified, valid driving licence.");
            }
        }

        if (driver.Licenses.Any(l => l.Status == LicenseStatus.PendingVerification))
        {
            review(LicensePendingVerification, "A licence record is waiting for verification.");
        }

        if (valid.Count == 0 || vehicle is null)
        {
            return;
        }

        if (vehicle.IsTrailerOnly)
        {
            block(VehicleNotDrivable, "A trailer is towed, not driven: assign the driver to the towing vehicle.");
            return;
        }

        var coverage = valid.Select(l => (Class: classes[l.LicenseClassId], Result: classes[l.LicenseClassId].Covers(vehicle))).ToList();
        var covering = coverage.Where(c => c.Result == LicenseCoverage.Covered).ToList();
        if (covering.Count > 0)
        {
            if (covering.All(c => !c.Class.IsActive))
            {
                review(LicenseClassInactive, "The licence class that covers this vehicle is no longer offered; review its classification.");
            }

            return;
        }

        if (coverage.Any(c => c.Result == LicenseCoverage.TrailerWeightUnknown))
        {
            review(TrailerWeightUnknown, "The trailer's weight is not recorded, so the required licence class cannot be determined.");
        }
        else if (coverage.Any(c => c.Result == LicenseCoverage.TrailerNotCovered))
        {
            block(LicenseClassNoTrailer, "The driver's licence classes do not cover this vehicle's trailer or tractor combination.");
        }
        else
        {
            block(LicenseClassInsufficient, "The driver's licence classes do not cover this vehicle's gross weight.");
        }
    }

    private static void CheckOrganization(Driver driver, OrganizationFacts organization, DateOnly today, Action<string, string> block)
    {
        var affiliation = driver.OpenAffiliationWith(organization.OrganizationId);
        if (affiliation is null)
        {
            block(NotAffiliatedWithOrganization, "The driver is not affiliated with this organization.");
        }
        else if (affiliation.Status == Affiliations.AffiliationStatus.Suspended)
        {
            block(AffiliationSuspended, "The driver's affiliation with this organization is suspended.");
        }
        else if (!affiliation.IsInEffectOn(today))
        {
            block(AffiliationNotStarted, "The driver's affiliation with this organization has not started yet.");
        }

        if (affiliation is not null && !organization.DriverMembershipActive)
        {
            block(DriverMembershipInactive, "The driver is no longer an active member with the DRIVER role of this organization.");
        }

        if (!organization.OrganizationActive)
        {
            block(OrganizationNotActive, "The organization is not active.");
        }
    }
}
