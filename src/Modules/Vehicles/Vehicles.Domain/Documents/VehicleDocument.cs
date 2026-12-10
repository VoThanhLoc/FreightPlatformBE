using BuildingBlocks.Domain;
using Vehicles.Domain.Common;

namespace Vehicles.Domain.Documents;

/// <summary>
/// Metadata and verification lifecycle of a vehicle document. The file itself belongs in external storage under
/// <see cref="FileStorageKey"/>, which the server generates (never from client input). Documents can be private
/// (ownership proof): who may read which type is decided by the Vehicles access policy.
/// </summary>
public sealed class VehicleDocument : AggregateRoot<Guid>
{
    public const int FileStorageKeyMaxLength = 200;
    public const int RejectionReasonMaxLength = 500;

    private VehicleDocument(Guid id, Guid vehicleId, VehicleDocumentType documentType, string fileStorageKey, string originalFileName, string contentType, long fileSize, DateOnly? issuedAt, DateOnly? expiresAt, Guid uploadedByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        VehicleId = vehicleId;
        DocumentType = documentType;
        FileStorageKey = fileStorageKey;
        OriginalFileName = originalFileName;
        ContentType = contentType;
        FileSize = fileSize;
        IssuedAt = issuedAt;
        ExpiresAt = expiresAt;
        UploadedByUserId = uploadedByUserId;
        Status = VehicleDocumentStatus.PendingUpload;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid VehicleId { get; private set; }

    public VehicleDocumentType DocumentType { get; private set; }

    /// <summary>Server-generated key in the (future) document storage: <c>vehicles/{vehicleId}/documents/{documentId}</c>.</summary>
    public string FileStorageKey { get; private set; }

    public string OriginalFileName { get; private set; }

    public string ContentType { get; private set; }

    /// <summary>Declared size in bytes; to be confirmed by the storage integration.</summary>
    public long FileSize { get; private set; }

    /// <summary>Issue date printed on the document (UTC calendar date).</summary>
    public DateOnly? IssuedAt { get; private set; }

    /// <summary>Expiry printed on the document (last valid day).</summary>
    public DateOnly? ExpiresAt { get; private set; }

    public VehicleDocumentStatus Status { get; private set; }

    /// <summary>The user who registered (and is expected to upload) the document.</summary>
    public Guid UploadedByUserId { get; private set; }

    /// <summary>When the storage integration confirmed the file; null while <see cref="VehicleDocumentStatus.PendingUpload"/>.</summary>
    public DateTimeOffset? UploadedAt { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    public Guid? VerifiedByUserId { get; private set; }

    public string? RejectionReason { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>
    /// Types an operator of the vehicle (active agreement) may read: what is needed to use the vehicle on the road.
    /// Ownership proof, agreements of other parties and other documents stay with the managing party.
    /// </summary>
    public static bool IsVisibleToOperators(VehicleDocumentType type) =>
        type is VehicleDocumentType.VehicleRegistration or VehicleDocumentType.VehicleInsurance or VehicleDocumentType.InspectionCertificate;

    public static VehicleDocument Register(Guid vehicleId, VehicleDocumentType documentType, DocumentFile file, DateOnly? issuedAt, DateOnly? expiresAt, Guid uploadedByUserId, DateTimeOffset now)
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
        return new VehicleDocument(
            id, vehicleId, documentType, $"vehicles/{vehicleId:N}/documents/{id:N}",
            file.OriginalFileName, file.ContentType, file.FileSize, issuedAt, expiresAt, uploadedByUserId, now);
    }

    /// <summary>Called by the storage integration once the file is stored. Not reachable from the API yet.</summary>
    public void MarkUploaded(DateTimeOffset now)
    {
        EnsureStatus(VehicleDocumentStatus.PendingUpload, "Document.NotPendingUpload", "Only a document waiting for its file can be marked as uploaded.");
        Status = VehicleDocumentStatus.Uploaded;
        UploadedAt = now;
        UpdatedAt = now;
    }

    /// <summary>Requests review of an uploaded document. A document without a stored file cannot be submitted.</summary>
    public void SubmitForVerification(DateTimeOffset now)
    {
        EnsureStatus(VehicleDocumentStatus.Uploaded, "Document.FileNotUploaded", "Only a document whose file has been uploaded can be submitted for verification.");
        Status = VehicleDocumentStatus.PendingVerification;
        UpdatedAt = now;
    }

    public void Verify(Guid verifiedByUserId, DateTimeOffset now)
    {
        EnsureStatus(VehicleDocumentStatus.PendingVerification, "Document.NotAwaitingVerification", "Only a document pending verification can be verified.");
        Status = VehicleDocumentStatus.Verified;
        VerifiedAt = now;
        VerifiedByUserId = verifiedByUserId;
        UpdatedAt = now;
    }

    public void Reject(Guid verifiedByUserId, string reason, DateTimeOffset now)
    {
        EnsureStatus(VehicleDocumentStatus.PendingVerification, "Document.NotAwaitingVerification", "Only a document pending verification can be rejected.");
        Status = VehicleDocumentStatus.Rejected;
        VerifiedAt = now;
        VerifiedByUserId = verifiedByUserId;
        RejectionReason = Reason.Require(reason, RejectionReasonMaxLength, "Document.RejectionReasonInvalid");
        UpdatedAt = now;
    }

    public void Archive(DateTimeOffset now)
    {
        if (Status == VehicleDocumentStatus.Archived)
        {
            throw new DomainException("Document.AlreadyArchived", "The document is already archived.");
        }

        Status = VehicleDocumentStatus.Archived;
        ArchivedAt = now;
        UpdatedAt = now;
    }

    private void EnsureStatus(VehicleDocumentStatus expected, string code, string message)
    {
        if (Status != expected)
        {
            throw new DomainException(code, message);
        }
    }
}
