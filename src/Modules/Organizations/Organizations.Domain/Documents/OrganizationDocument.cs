using BuildingBlocks.Domain;
using Organizations.Domain.Common;

namespace Organizations.Domain.Documents;

/// <summary>
/// Metadata and verification lifecycle of an organization document (business registration, licence, ...). The file itself
/// lives in external storage under <see cref="FileStorageKey"/>, which the server generates: it never contains client input.
/// </summary>
public sealed class OrganizationDocument : AggregateRoot<Guid>
{
    public const int FileStorageKeyMaxLength = 200;
    public const int RejectionReasonMaxLength = 500;

    private OrganizationDocument(Guid id, Guid organizationId, DocumentType documentType, string fileStorageKey, string originalFileName, string contentType, long fileSize, Guid uploadedByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        OrganizationId = organizationId;
        DocumentType = documentType;
        FileStorageKey = fileStorageKey;
        OriginalFileName = originalFileName;
        ContentType = contentType;
        FileSize = fileSize;
        UploadedByUserId = uploadedByUserId;
        Status = DocumentStatus.PendingUpload;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid OrganizationId { get; private set; }

    public DocumentType DocumentType { get; private set; }

    /// <summary>Server-generated key of the file in the (future) document storage: <c>organizations/{organizationId}/documents/{documentId}</c>.</summary>
    public string FileStorageKey { get; private set; }

    public string OriginalFileName { get; private set; }

    public string ContentType { get; private set; }

    /// <summary>Declared size in bytes; to be confirmed by the storage integration.</summary>
    public long FileSize { get; private set; }

    public DocumentStatus Status { get; private set; }

    /// <summary>The member who registered (and is expected to upload) the document.</summary>
    public Guid UploadedByUserId { get; private set; }

    /// <summary>When the storage integration confirmed the file; null while <see cref="DocumentStatus.PendingUpload"/>.</summary>
    public DateTimeOffset? UploadedAt { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    /// <summary>The platform operator who verified or rejected the document.</summary>
    public Guid? VerifiedByUserId { get; private set; }

    public string? RejectionReason { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static OrganizationDocument Register(Guid organizationId, DocumentType documentType, DocumentFile file, Guid uploadedByUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!Enum.IsDefined(documentType))
        {
            throw new DomainException("Document.TypeInvalid", "The document type is not valid.");
        }

        var id = Guid.CreateVersion7();
        return new OrganizationDocument(
            id, organizationId, documentType, $"organizations/{organizationId:N}/documents/{id:N}",
            file.OriginalFileName, file.ContentType, file.FileSize, uploadedByUserId, now);
    }

    /// <summary>Called by the storage integration once the file is stored. Not reachable from the API yet.</summary>
    public void MarkUploaded(DateTimeOffset now)
    {
        EnsureStatus(DocumentStatus.PendingUpload, "Document.NotPendingUpload", "Only a document waiting for its file can be marked as uploaded.");
        Status = DocumentStatus.Uploaded;
        UploadedAt = now;
        UpdatedAt = now;
    }

    public void Verify(Guid verifiedByUserId, DateTimeOffset now)
    {
        EnsureStatus(DocumentStatus.Uploaded, "Document.NotAwaitingVerification", "Only an uploaded document can be verified.");
        Status = DocumentStatus.Verified;
        VerifiedAt = now;
        VerifiedByUserId = verifiedByUserId;
        RejectionReason = null;
        UpdatedAt = now;
    }

    public void Reject(Guid verifiedByUserId, string reason, DateTimeOffset now)
    {
        EnsureStatus(DocumentStatus.Uploaded, "Document.NotAwaitingVerification", "Only an uploaded document can be rejected.");
        var normalizedReason = ContactIdentifiers.CollapseWhitespace(reason);
        if (normalizedReason is null || normalizedReason.Length > RejectionReasonMaxLength)
        {
            throw new DomainException("Document.RejectionReasonInvalid", $"A rejection reason of at most {RejectionReasonMaxLength} characters is required.");
        }

        Status = DocumentStatus.Rejected;
        VerifiedAt = now;
        VerifiedByUserId = verifiedByUserId;
        RejectionReason = normalizedReason;
        UpdatedAt = now;
    }

    public void Archive(DateTimeOffset now)
    {
        if (Status == DocumentStatus.Archived)
        {
            throw new DomainException("Document.AlreadyArchived", "The document is already archived.");
        }

        Status = DocumentStatus.Archived;
        ArchivedAt = now;
        UpdatedAt = now;
    }

    private void EnsureStatus(DocumentStatus expected, string code, string message)
    {
        if (Status != expected)
        {
            throw new DomainException(code, message);
        }
    }
}
