using BuildingBlocks.Application.Results;
using Vehicles.Application.Access;
using Vehicles.Application.Common;
using Vehicles.Contracts;

namespace Vehicles.Application.Eligibility;

/// <summary>Eligibility check over HTTP, for the vehicle's managing party or operators (VEHICLES.VEHICLE.READ).</summary>
public sealed class CheckEligibilityHandler(VehicleContextLoader loader, EligibilityEvaluator evaluator)
{
    public async Task<Result<VehicleEligibilityResult>> HandleAsync(Guid vehicleId, VehicleRequirements requirements, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForReadAsync(vehicleId, VehiclePermissions.VehicleRead, cancellationToken);
        return loaded.IsFailure
            ? Result.Failure<VehicleEligibilityResult>(loaded.Error)
            : await evaluator.EvaluateAsync(loaded.Value.Vehicle, requirements, loaded.Value.Now, cancellationToken);
    }
}
