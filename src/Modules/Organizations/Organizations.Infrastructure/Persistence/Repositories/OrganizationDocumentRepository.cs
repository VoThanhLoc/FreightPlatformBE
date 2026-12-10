using Microsoft.EntityFrameworkCore;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Documents;

namespace Organizations.Infrastructure.Persistence.Repositories;

internal sealed class OrganizationDocumentRepository(OrganizationsDbContext context) : IOrganizationDocumentRepository
{
    public Task<OrganizationDocument?> GetAsync(Guid organizationId, Guid documentId, CancellationToken cancellationToken) =>
        context.OrganizationDocuments.SingleOrDefaultAsync(d => d.Id == documentId && d.OrganizationId == organizationId, cancellationToken);

    public Task<PagedResult<OrganizationDocument>> ListAsync(Guid organizationId, DocumentType? type, DocumentStatus? status, PageRequest page, CancellationToken cancellationToken)
    {
        var query = context.OrganizationDocuments.AsNoTracking().Where(d => d.OrganizationId == organizationId);
        if (type is { } documentType)
        {
            query = query.Where(d => d.DocumentType == documentType);
        }

        if (status is { } documentStatus)
        {
            query = query.Where(d => d.Status == documentStatus);
        }

        return query.OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.Id).ToPagedAsync(page, cancellationToken);
    }

    public void Add(OrganizationDocument document) => context.OrganizationDocuments.Add(document);
}
