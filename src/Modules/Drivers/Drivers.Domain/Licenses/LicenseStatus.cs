namespace Drivers.Domain.Licenses;

/// <summary>
/// <c>DRAFT → PENDING_VERIFICATION → VERIFIED | REJECTED</c>; a draft or pending record can be <c>WITHDRAWN</c> by the
/// driver; a verified record becomes <c>SUPERSEDED</c> when a newer record of the same class is verified. Records are never
/// deleted, so the licence history stays complete.
/// </summary>
public enum LicenseStatus
{
    Draft = 1,
    PendingVerification = 2,
    Verified = 3,
    Rejected = 4,
    Withdrawn = 5,
    Superseded = 6,
}
