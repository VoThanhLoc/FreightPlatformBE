using BuildingBlocks.Application.Abstractions;
using Vehicles.Application.Abstractions;
using Vehicles.Contracts;

namespace Vehicles.Application.Eligibility;

/// <summary>Implements the public <see cref="IVehicleEligibilityService"/> for other modules (no caller authorization; see the contract).</summary>
internal sealed class VehicleEligibilityService(IVehicleRepository vehicles, EligibilityEvaluator evaluator, IDateTimeProvider clock) : IVehicleEligibilityService
{
    public async Task<VehicleEligibilityResult?> CheckAsync(Guid vehicleId, VehicleRequirements requirements, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        var vehicle = await vehicles.GetAggregateAsync(vehicleId, cancellationToken);
        if (vehicle is null)
        {
            return null;
        }

        var result = await evaluator.EvaluateAsync(vehicle, requirements, clock.UtcNow, cancellationToken);
        return result.IsSuccess
            ? result.Value
            : throw new ArgumentException($"Invalid vehicle requirements: {result.Error.Code}.", nameof(requirements));
    }
}
