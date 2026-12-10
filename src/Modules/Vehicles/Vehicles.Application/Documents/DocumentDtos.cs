using Vehicles.Domain.Common;
using Vehicles.Domain.Documents;

namespace Vehicles.Application.Documents;

public sealed record RegisterVehicleDocumentCommand(Guid VehicleId, string? DocumentType, string? OriginalFileName, string? ContentType, long FileSize, DateOnly? IssuedAt, DateOnly? ExpiresAt);

/// <summary>Document metadata. The storage key is internal and never returned.</summary>
public sealed record VehicleDocumentDto(
    Guid Id,
    Guid VehicleId,
    string DocumentType,
    string OriginalFileName,
    string ContentType,
    long FileSize,
    DateOnly? IssuedAt,
    DateOnly? ExpiresAt,
    string Status,
    Guid UploadedByUserId,
    DateTimeOffset? UploadedAt,
    DateTimeOffset? VerifiedAt,
    Guid? VerifiedByUserId,
    string? RejectionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static VehicleDocumentDto From(VehicleDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new VehicleDocumentDto(
            document.Id, document.VehicleId, EnumCode.ToCode(document.DocumentType), document.OriginalFileName, document.ContentType, document.FileSize,
            document.IssuedAt, document.ExpiresAt, EnumCode.ToCode(document.Status), document.UploadedByUserId, document.UploadedAt,
            document.VerifiedAt, document.VerifiedByUserId, document.RejectionReason, document.CreatedAt, document.UpdatedAt);
    }
}
