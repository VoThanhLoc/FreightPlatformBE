using Vehicles.Domain.MasterData;

namespace Vehicles.Application.Abstractions;

/// <summary>Read access to the configurable vehicle and body types.</summary>
public interface IVehicleMasterData
{
    /// <summary>All vehicle types (with their compatible body types) and all body types, active or not.</summary>
    Task<(IReadOnlyList<VehicleType> VehicleTypes, IReadOnlyList<VehicleBodyType> BodyTypes)> GetAllAsync(CancellationToken cancellationToken);
}
