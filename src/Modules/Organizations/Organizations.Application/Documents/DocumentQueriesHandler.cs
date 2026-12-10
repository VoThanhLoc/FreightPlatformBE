using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Common;
using Organizations.Domain.Documents;
using Organizations.Domain.Roles;

namespace Organizations.Application.Documents;

/// <summary>Reads document metadata (ORGANIZATIONS.DOCUMENT.READ: OWNER, ADMIN, MANAGER, ACCOUNTANT).</summary>
public sealed class DocumentQueriesHandler(OrganizationAccessGuard guard, IOrganizationDocumentRepository documents)
{
    public async Task<Result<PagedResult<OrganizationDocumentDto>>> ListAsync(Guid organizationId, string? type, string? status, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.DocumentRead, requireActiveOrganization: false, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<PagedResult<OrganizationDocumentDto>>(access.Error);
        }

        DocumentType? typeFilter = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            if (!EnumCode.TryParse<DocumentType>(type, out var parsedType))
            {
                return Result.Failure<PagedResult<OrganizationDocumentDto>>(OrganizationErrors.DocumentTypeInvalid);
            }

            typeFilter = parsedType;
        }

        DocumentStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!EnumCode.TryParse<DocumentStatus>(status, out var parsedStatus))
            {
                return Result.Failure<PagedResult<OrganizationDocumentDto>>(OrganizationErrors.DocumentStatusInvalid);
            }

            statusFilter = parsedStatus;
        }

        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<OrganizationDocumentDto>>(paging.Error);
        }

        var result = await documents.ListAsync(organizationId, typeFilter, statusFilter, paging.Value, cancellationToken);
        return Result.Success(result.Map(OrganizationDocumentDto.From));
    }

    public async Task<Result<OrganizationDocumentDto>> GetAsync(Guid organizationId, Guid documentId, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.DocumentRead, requireActiveOrganization: false, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<OrganizationDocumentDto>(access.Error);
        }

        var document = await documents.GetAsync(organizationId, documentId, cancellationToken);
        return document is null
            ? Result.Failure<OrganizationDocumentDto>(OrganizationErrors.DocumentNotFound)
            : Result.Success(OrganizationDocumentDto.From(document));
    }
}
