using Organizations.Domain.Common;
using Organizations.Domain.Documents;

namespace Organizations.Application.Documents;

public sealed record RegisterDocumentCommand(Guid OrganizationId, string? DocumentType, string? OriginalFileName, string? ContentType, long FileSize);

/// <summary>
/// Document metadata. The internal storage key is not exposed: clients will receive an upload/download link from the
/// future storage integration instead.
/// </summary>
public sealed record OrganizationDocumentDto(
    Guid Id,
    Guid OrganizationId,
    string DocumentType,
    string OriginalFileName,
    string ContentType,
    long FileSize,
    string Status,
    Guid UploadedByUserId,
    DateTimeOffset? UploadedAt,
    DateTimeOffset? VerifiedAt,
    Guid? VerifiedByUserId,
    string? RejectionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static OrganizationDocumentDto From(OrganizationDocument document) =>
        new(
            document.Id,
            document.OrganizationId,
            EnumCode.ToCode(document.DocumentType),
            document.OriginalFileName,
            document.ContentType,
            document.FileSize,
            EnumCode.ToCode(document.Status),
            document.UploadedByUserId,
            document.UploadedAt,
            document.VerifiedAt,
            document.VerifiedByUserId,
            document.RejectionReason,
            document.CreatedAt,
            document.UpdatedAt);
}
