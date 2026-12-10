using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Abstractions;

public interface IVehicleRepository
{
    /// <summary>The vehicle with its ownerships, operating agreements and inspections (tracked), or null.</summary>
    Task<Vehicle?> GetAggregateAsync(Guid vehicleId, CancellationToken cancellationToken);

    /// <summary>Whether a vehicle that is not decommissioned already uses the normalized plate.</summary>
    Task<bool> LicensePlateInUseAsync(string licensePlate, CancellationToken cancellationToken);

    void Add(Vehicle vehicle);
}
