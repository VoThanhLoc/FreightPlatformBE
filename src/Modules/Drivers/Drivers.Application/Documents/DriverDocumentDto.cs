using Drivers.Domain.Common;
using Drivers.Domain.Documents;

namespace Drivers.Application.Documents;

/// <summary>Document metadata. The storage key is internal and never returned; <c>PENDING_UPLOAD</c> means no file exists.</summary>
public sealed record DriverDocumentDto(
    Guid Id,
    Guid DriverId,
    string DocumentType,
    string OriginalFileName,
    string ContentType,
    long FileSize,
    DateOnly? IssuedAt,
    DateOnly? ExpiresAt,
    string Status,
    DateTimeOffset? UploadedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static DriverDocumentDto From(DriverDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new DriverDocumentDto(
            document.Id, document.DriverId, EnumCode.ToCode(document.DocumentType), document.OriginalFileName, document.ContentType, document.FileSize,
            document.IssuedAt, document.ExpiresAt, EnumCode.ToCode(document.Status), document.UploadedAt, document.CreatedAt, document.UpdatedAt);
    }
}
