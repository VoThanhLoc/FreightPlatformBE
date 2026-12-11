using BuildingBlocks.Domain;
using Drivers.Domain.Common;

namespace Drivers.Domain.Documents;

/// <summary>
/// Metadata of a driver's document. No file storage is integrated: a document is registered <c>PENDING_UPLOAD</c> with a
/// server-generated <see cref="FileStorageKey"/> and stays so until a storage integration confirms the file
/// (<see cref="MarkUploaded"/>, not reachable from the API). Registration never claims a file exists.
/// Visibility: the driver sees all their documents; affiliated organizations only <see cref="IsVisibleToOrganizations"/>
/// types (identity cards and other documents stay private to the driver).
/// </summary>
public sealed class DriverDocument : AggregateRoot<Guid>
{
    public const int FileStorageKeyMaxLength = 200;

    // Also used by EF Core when materializing.
    private DriverDocument(Guid id, Guid driverId, DriverDocumentType documentType, string fileStorageKey, string originalFileName, string contentType, long fileSize, DateOnly? issuedAt, DateOnly? expiresAt, Guid uploadedByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        DriverId = driverId;
        DocumentType = documentType;
        FileStorageKey = fileStorageKey;
        OriginalFileName = originalFileName;
        ContentType = contentType;
        FileSize = fileSize;
        IssuedAt = issuedAt;
        ExpiresAt = expiresAt;
        UploadedByUserId = uploadedByUserId;
        Status = DriverDocumentStatus.PendingUpload;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid DriverId { get; private set; }

    public DriverDocumentType DocumentType { get; private set; }

    /// <summary>Server-generated key in the (future) document storage: <c>drivers/{driverId}/documents/{documentId}</c>. Never returned.</summary>
    public string FileStorageKey { get; private set; }

    public string OriginalFileName { get; private set; }

    public string ContentType { get; private set; }

    /// <summary>Declared size in bytes; to be confirmed by the storage integration.</summary>
    public long FileSize { get; private set; }

    public DateOnly? IssuedAt { get; private set; }

    public DateOnly? ExpiresAt { get; private set; }

    public DriverDocumentStatus Status { get; private set; }

    public Guid UploadedByUserId { get; private set; }

    /// <summary>When the storage integration confirmed the file; null while <see cref="DriverDocumentStatus.PendingUpload"/>.</summary>
    public DateTimeOffset? UploadedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static bool IsVisibleToOrganizations(DriverDocumentType type) =>
        type is DriverDocumentType.DrivingLicense or DriverDocumentType.HealthCertificate;

    public static DriverDocument Register(Guid driverId, DriverDocumentType documentType, DocumentFile file, DateOnly? issuedAt, DateOnly? expiresAt, Guid uploadedByUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!Enum.IsDefined(documentType))
        {
            throw new DomainException("Document.TypeInvalid", "The document type is not valid.");
        }

        if (issuedAt is { } issued && (issued > Text.UtcDate(now) || (expiresAt is { } expiry && expiry < issued)))
        {
            throw new DomainException("Document.DatesInvalid", "The issue date cannot be in the future or after the expiry date.");
        }

        var id = Guid.CreateVersion7();
        return new DriverDocument(
            id, driverId, documentType, $"drivers/{driverId:N}/documents/{id:N}",
            file.OriginalFileName, file.ContentType, file.FileSize, issuedAt, expiresAt, uploadedByUserId, now);
    }

    /// <summary>Called by the storage integration once the file is stored. Not reachable from the API yet.</summary>
    public void MarkUploaded(DateTimeOffset now)
    {
        if (Status != DriverDocumentStatus.PendingUpload)
        {
            throw new DomainException("Document.NotPendingUpload", "Only a document waiting for its file can be marked as uploaded.");
        }

        Status = DriverDocumentStatus.Uploaded;
        UploadedAt = now;
        UpdatedAt = now;
    }

    /// <summary>Whether the document may back a licence record: a driving licence that is not rejected or archived.</summary>
    public bool CanSupportLicense => DocumentType == DriverDocumentType.DrivingLicense && Status is not (DriverDocumentStatus.Rejected or DriverDocumentStatus.Archived);
}
