using BuildingBlocks.Application.Results;
using Drivers.Application.Access;
using Drivers.Application.Common;
using Drivers.Contracts;
using Vehicles.Contracts;

namespace Drivers.Application.Eligibility;

/// <summary>
/// <c>POST /api/drivers/{driverId}/eligibility-checks</c>. The driver checks themself, or an organization member with
/// DRIVERS.DRIVER.READ checks an affiliated driver. An organization can only check eligibility for one of the caller's
/// own organizations, and a vehicle only when the caller (or one of their organizations) owns or operates it, so the
/// check reveals nothing about other organizations or vehicles.
/// </summary>
public sealed class CheckDriverEligibilityHandler(DriverContextLoader loader, IVehicleDirectory vehicles, DriverEligibilityEvaluator evaluator)
{
    public async Task<Result<DriverEligibilityResult>> CheckAsync(Guid driverId, Guid? organizationId, Guid? vehicleId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForReadAsync(driverId, DriverPermissions.DriverRead, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverEligibilityResult>(loaded.Error);
        }

        var context = loaded.Value;
        if (organizationId is { } orgId && context.Caller.RequireOrganizationRead(orgId, DriverPermissions.DriverRead) is { IsFailure: true } denied)
        {
            return Result.Failure<DriverEligibilityResult>(denied.Error);
        }

        VehicleFacts? vehicle = null;
        if (vehicleId is { } id)
        {
            vehicle = await vehicles.GetVehicleFactsAsync(id, cancellationToken);
            if (vehicle is null || !CallerOwnsOrOperates(vehicle, context.Caller))
            {
                return Result.Failure<DriverEligibilityResult>(DriverErrors.VehicleNotFound);
            }
        }

        return Result.Success(await evaluator.EvaluateAsync(context.Driver, organizationId, vehicle, context.Now, cancellationToken));
    }

    internal static bool CallerOwnsOrOperates(VehicleFacts vehicle, DriverCaller caller)
    {
        var parties = new List<VehicleParty> { new(VehicleParties.User, caller.UserId) };
        parties.AddRange(caller.Organizations.Select(g => new VehicleParty(VehicleParties.Organization, g.OrganizationId)));
        return parties.Any(p => p == vehicle.VerifiedOwner || vehicle.AuthorizedOperators.Contains(p));
    }
}
