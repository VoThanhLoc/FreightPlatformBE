namespace Vehicles.Domain.Inspections;

/// <summary>
/// Review of an inspection record: <c>Draft → PendingVerification → Approved | Rejected</c>. Only an approved record counts
/// for eligibility; only a platform operator approves or rejects.
/// </summary>
public enum InspectionVerificationStatus
{
    Draft = 1,
    PendingVerification = 2,
    Approved = 3,
    Rejected = 4,
}
