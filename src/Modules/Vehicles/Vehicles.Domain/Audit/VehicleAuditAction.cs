namespace Vehicles.Domain.Audit;

/// <summary>Sensitive operations recorded in the Vehicles audit log (codes in UPPER_SNAKE_CASE).</summary>
public enum VehicleAuditAction
{
    VehicleRegistered = 1,
    VehicleUpdated = 2,
    VehicleStatusChanged = 3,
    OwnershipClaimed = 10,
    OwnershipTransferRequested = 11,
    OwnershipClaimWithdrawn = 12,
    OwnershipVerified = 13,
    OwnershipRejected = 14,
    AgreementCreated = 20,
    AgreementSubmitted = 21,
    AgreementVerified = 22,
    AgreementRejected = 23,
    AgreementTerminated = 24,
    DocumentRegistered = 30,
    InspectionRecorded = 40,
    InspectionSubmitted = 41,
    InspectionApproved = 42,
    InspectionRejected = 43,
}
