using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Audit;
using Organizations.Domain.Common;
using Organizations.Domain.Documents;
using Organizations.Domain.Roles;

namespace Organizations.Application.Documents;

/// <summary>
/// Registers document metadata (ORGANIZATIONS.DOCUMENT.MANAGE: OWNER, ADMIN). The document starts <c>PENDING_UPLOAD</c>:
/// no file storage is integrated yet, so no file is accepted and none is claimed to exist.
/// </summary>
public sealed class RegisterDocumentHandler(
    OrganizationAccessGuard guard,
    IOrganizationDocumentRepository documents,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    IDateTimeProvider clock)
{
    public async Task<Result<OrganizationDocumentDto>> HandleAsync(RegisterDocumentCommand command, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(command.OrganizationId, OrganizationPermissions.DocumentManage, requireActiveOrganization: true, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<OrganizationDocumentDto>(access.Error);
        }

        if (!EnumCode.TryParse<DocumentType>(command.DocumentType, out var type))
        {
            return Result.Failure<OrganizationDocumentDto>(OrganizationErrors.DocumentTypeInvalid);
        }

        if (!DocumentFile.TryCreate(command.OriginalFileName, command.ContentType, command.FileSize, out var file, out var failure))
        {
            return Result.Failure<OrganizationDocumentDto>(OrganizationErrors.Validation(failure));
        }

        var now = clock.UtcNow;
        var document = OrganizationDocument.Register(command.OrganizationId, type, file, access.Value.UserId, now);
        documents.Add(document);
        auditLog.Add(OrganizationAuditEntry.Record(command.OrganizationId, access.Value.UserId, OrganizationAuditAction.DocumentRegistered, now, targetResourceId: document.Id, details: EnumCode.ToCode(type)));

        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
        {
            return Result.Failure<OrganizationDocumentDto>(error);
        }

        return Result.Success(OrganizationDocumentDto.From(document));
    }
}
