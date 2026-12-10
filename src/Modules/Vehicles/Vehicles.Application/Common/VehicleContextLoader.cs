using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Access;
using Vehicles.Domain.Common;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Common;

/// <summary>A vehicle aggregate loaded for a request, with the caller's access to it.</summary>
public sealed record VehicleContext(Vehicle Vehicle, VehicleCaller Caller, VehicleAccess Access, DateTimeOffset Now)
{
    public DateOnly Today => Text.UtcDate(Now);
}

/// <summary>Loads a vehicle and evaluates the caller's access (404 / 403 / 422 rules of <see cref="VehicleAccess"/>).</summary>
public sealed class VehicleContextLoader(IVehicleRepository vehicles, VehicleCallerResolver callers, IDateTimeProvider clock)
{
    public async Task<Result<VehicleContext>> LoadAsync(Guid vehicleId, CancellationToken cancellationToken)
    {
        var vehicle = await vehicles.GetAggregateAsync(vehicleId, cancellationToken);
        if (vehicle is null)
        {
            return Result.Failure<VehicleContext>(VehicleErrors.NotFound);
        }

        var caller = await callers.ResolveAsync(cancellationToken);
        var now = clock.UtcNow;
        var access = VehicleAccess.Evaluate(vehicle, caller, Text.UtcDate(now));
        return Result.Success(new VehicleContext(vehicle, caller, access, now));
    }

    public async Task<Result<VehicleContext>> ForReadAsync(Guid vehicleId, string permission, CancellationToken cancellationToken)
    {
        var context = await LoadAsync(vehicleId, cancellationToken);
        return context.IsSuccess && context.Value.Access.RequireRead(permission) is { } error ? Result.Failure<VehicleContext>(error) : context;
    }

    public async Task<Result<VehicleContext>> ForManagerChangeAsync(Guid vehicleId, string permission, CancellationToken cancellationToken)
    {
        var context = await LoadAsync(vehicleId, cancellationToken);
        return context.IsSuccess && context.Value.Access.RequireManagerChange(permission) is { } error ? Result.Failure<VehicleContext>(error) : context;
    }
}
