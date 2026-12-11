using BuildingBlocks.Application.Abstractions;
using Drivers.Application.Abstractions;
using Drivers.Contracts;
using Vehicles.Contracts;

namespace Drivers.Application.Eligibility;

/// <summary>Implements the public <see cref="IDriverEligibilityService"/> for other modules (no caller authorization; see the contract).</summary>
internal sealed class DriverEligibilityService(IDriverRepository drivers, IVehicleDirectory vehicles, DriverEligibilityEvaluator evaluator, IDateTimeProvider clock) : IDriverEligibilityService
{
    public async Task<DriverEligibilityResult?> CheckAsync(Guid driverId, DriverRequirements requirements, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        var driver = await drivers.GetAggregateAsync(driverId, cancellationToken);
        if (driver is null)
        {
            return null;
        }

        // An unknown vehicle is an explicit blocking reason (VEHICLE_NOT_FOUND), never an exception or a silent "no vehicle".
        var vehicle = requirements.VehicleId is { } vehicleId ? await vehicles.GetVehicleFactsAsync(vehicleId, cancellationToken) : null;
        var vehicleNotFound = requirements.VehicleId is not null && vehicle is null;
        return await evaluator.EvaluateAsync(driver, requirements.OrganizationId, vehicle, clock.UtcNow, cancellationToken, vehicleNotFound);
    }
}
