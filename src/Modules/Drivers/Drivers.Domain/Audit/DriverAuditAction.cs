namespace Drivers.Domain.Audit;

/// <summary>Sensitive operations recorded in the Drivers audit log.</summary>
public enum DriverAuditAction
{
    DriverRegistered = 1,
    ProfileUpdated = 2,
    StatusChanged = 3,
    LicenseRecorded = 10,
    LicenseSubmitted = 11,
    LicenseWithdrawn = 12,
    LicenseVerified = 13,
    LicenseRejected = 14,
    DocumentRegistered = 20,
    AffiliationCreated = 30,
    AffiliationSuspended = 31,
    AffiliationReactivated = 32,
    AffiliationTerminated = 33,
    AssignmentCreated = 40,
    AssignmentEnded = 41,
}
