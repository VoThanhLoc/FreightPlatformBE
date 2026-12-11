namespace Drivers.Domain.Documents;

/// <summary>
/// <c>PENDING_UPLOAD → UPLOADED → PENDING_VERIFICATION → VERIFIED | REJECTED</c>, any → <c>ARCHIVED</c>. Only
/// <c>PENDING_UPLOAD</c> is reachable today (no file storage).
/// </summary>
public enum DriverDocumentStatus
{
    PendingUpload = 1,
    Uploaded = 2,
    PendingVerification = 3,
    Verified = 4,
    Rejected = 5,
    Archived = 6,
}
