using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Audit;
using Organizations.Domain.Roles;

namespace Organizations.Application.Documents;

/// <summary>Archives (withdraws) a document; the metadata is kept for audit (ORGANIZATIONS.DOCUMENT.MANAGE).</summary>
public sealed class ArchiveDocumentHandler(
    OrganizationAccessGuard guard,
    IOrganizationDocumentRepository documents,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    IDateTimeProvider clock)
{
    public async Task<Result<OrganizationDocumentDto>> HandleAsync(Guid organizationId, Guid documentId, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.DocumentManage, requireActiveOrganization: true, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<OrganizationDocumentDto>(access.Error);
        }

        var document = await documents.GetAsync(organizationId, documentId, cancellationToken);
        if (document is null)
        {
            return Result.Failure<OrganizationDocumentDto>(OrganizationErrors.DocumentNotFound);
        }

        var now = clock.UtcNow;
        document.Archive(now);
        auditLog.Add(OrganizationAuditEntry.Record(organizationId, access.Value.UserId, OrganizationAuditAction.DocumentArchived, now, targetResourceId: document.Id));

        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
        {
            return Result.Failure<OrganizationDocumentDto>(error);
        }

        return Result.Success(OrganizationDocumentDto.From(document));
    }
}
