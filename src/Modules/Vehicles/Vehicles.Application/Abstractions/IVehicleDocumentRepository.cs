using Vehicles.Application.Common;
using Vehicles.Domain.Documents;

namespace Vehicles.Application.Abstractions;

public interface IVehicleDocumentRepository
{
    Task<VehicleDocument?> GetAsync(Guid vehicleId, Guid documentId, CancellationToken cancellationToken);

    /// <param name="types">Only these types; null for all.</param>
    Task<PagedResult<VehicleDocument>> ListAsync(Guid vehicleId, IReadOnlyCollection<VehicleDocumentType>? types, VehicleDocumentStatus? status, PageRequest page, CancellationToken cancellationToken);

    void Add(VehicleDocument document);
}
