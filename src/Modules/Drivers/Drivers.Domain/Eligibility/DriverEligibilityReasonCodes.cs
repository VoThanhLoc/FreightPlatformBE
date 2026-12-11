namespace Drivers.Domain.Eligibility;

/// <summary>Stable reason codes of <see cref="DriverEligibilityPolicy"/> (published through Drivers.Contracts).</summary>
public static class DriverEligibilityReasonCodes
{
    // Blocking
    public const string DriverNotActive = "DRIVER_NOT_ACTIVE";
    public const string AccountInactive = "ACCOUNT_INACTIVE";
    public const string NoVerifiedLicense = "NO_VERIFIED_LICENSE";
    public const string LicenseExpired = "LICENSE_EXPIRED";
    public const string LicenseClassInsufficient = "LICENSE_CLASS_INSUFFICIENT";
    public const string LicenseClassNoTrailer = "LICENSE_CLASS_NO_TRAILER";
    public const string VehicleNotDrivable = "VEHICLE_NOT_DRIVABLE";
    public const string NotAffiliatedWithOrganization = "NOT_AFFILIATED_WITH_ORGANIZATION";
    public const string AffiliationSuspended = "AFFILIATION_SUSPENDED";
    public const string AffiliationNotStarted = "AFFILIATION_NOT_STARTED";
    public const string DriverMembershipInactive = "DRIVER_MEMBERSHIP_INACTIVE";
    public const string OrganizationNotActive = "ORGANIZATION_NOT_ACTIVE";
    public const string VehicleNotFound = "VEHICLE_NOT_FOUND";

    // Review
    public const string LicensePendingVerification = "LICENSE_PENDING_VERIFICATION";
    public const string LicenseClassInactive = "LICENSE_CLASS_INACTIVE";
    public const string TrailerWeightUnknown = "TRAILER_WEIGHT_UNKNOWN";
}
