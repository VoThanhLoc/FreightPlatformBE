using Organizations.Application.Common;
using Organizations.Domain.Documents;

namespace Organizations.Application.Abstractions;

public interface IOrganizationDocumentRepository
{
    /// <summary>The document of the organization, tracked; null when it belongs to another organization.</summary>
    Task<OrganizationDocument?> GetAsync(Guid organizationId, Guid documentId, CancellationToken cancellationToken);

    /// <summary>Documents of the organization, newest first, not tracked.</summary>
    Task<PagedResult<OrganizationDocument>> ListAsync(Guid organizationId, DocumentType? type, DocumentStatus? status, PageRequest page, CancellationToken cancellationToken);

    void Add(OrganizationDocument document);
}
