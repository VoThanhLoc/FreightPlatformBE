using Drivers.Application.Common;
using Drivers.Domain.Documents;

namespace Drivers.Application.Abstractions;

public interface IDriverDocumentRepository
{
    Task<DriverDocument?> GetAsync(Guid driverId, Guid documentId, CancellationToken cancellationToken);

    /// <param name="types">Only these types.</param>
    Task<PagedResult<DriverDocument>> ListAsync(Guid driverId, IReadOnlyCollection<DriverDocumentType> types, DriverDocumentStatus? status, PageRequest page, CancellationToken cancellationToken);

    void Add(DriverDocument document);
}
