using Drivers.Domain.Assignments;

namespace Drivers.Application.Abstractions;

public interface IAssignmentRepository
{
    Task<DriverVehicleAssignment?> GetAsync(Guid assignmentId, CancellationToken cancellationToken);

    /// <summary>The driver's assignments with status <c>ACTIVE</c> (including future and past-due ones), tracked.</summary>
    Task<IReadOnlyList<DriverVehicleAssignment>> ListActiveForDriverAsync(Guid driverId, CancellationToken cancellationToken);

    /// <summary>The vehicle's assignments with status <c>ACTIVE</c>, tracked.</summary>
    Task<IReadOnlyList<DriverVehicleAssignment>> ListActiveForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken);

    void Add(DriverVehicleAssignment assignment);
}
