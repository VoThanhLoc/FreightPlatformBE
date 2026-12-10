namespace Organizations.Domain.Documents;

/// <summary>
/// Document lifecycle: <c>PendingUpload → Uploaded → Verified | Rejected</c>, and any non-archived state <c>→ Archived</c>.
/// No file storage provider is integrated yet, so documents registered through the API stay <see cref="PendingUpload"/>:
/// the module never claims that a file exists.
/// </summary>
public enum DocumentStatus
{
    /// <summary>Metadata registered and a storage key reserved; the file has not been received.</summary>
    PendingUpload = 1,

    /// <summary>The storage integration confirmed the file exists; awaiting verification.</summary>
    Uploaded = 2,

    Verified = 3,
    Rejected = 4,

    /// <summary>Withdrawn by the organization; kept for audit. Terminal.</summary>
    Archived = 5,
}
