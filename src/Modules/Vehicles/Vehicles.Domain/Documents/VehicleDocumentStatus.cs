namespace Vehicles.Domain.Documents;

/// <summary>
/// Document lifecycle: <c>PendingUpload → Uploaded → PendingVerification → Verified | Rejected</c>, and any non-archived
/// state <c>→ Archived</c>. Upload and verification are separate steps. No file storage provider is integrated yet, so
/// documents registered through the API stay <see cref="PendingUpload"/>: the module never claims that a file exists.
/// </summary>
public enum VehicleDocumentStatus
{
    /// <summary>Metadata registered and a storage key reserved; the file has not been received.</summary>
    PendingUpload = 1,

    /// <summary>The storage integration confirmed the file exists.</summary>
    Uploaded = 2,

    PendingVerification = 3,
    Verified = 4,
    Rejected = 5,

    /// <summary>Withdrawn; kept for audit. Terminal.</summary>
    Archived = 6,
}
