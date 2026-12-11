using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Drivers.Application.Abstractions;
using Drivers.Application.Access;
using Drivers.Domain.Common;
using Drivers.Domain.Drivers;

namespace Drivers.Application.Common;

/// <summary>A driver aggregate loaded for a request, with the caller's access to it.</summary>
public sealed record DriverContext(Driver Driver, DriverCaller Caller, DriverAccess Access, DateTimeOffset Now)
{
    public DateOnly Today => Text.UtcDate(Now);
}

/// <summary>Loads a driver and evaluates the caller's access (404 / 403 rules of <see cref="DriverAccess"/>).</summary>
public sealed class DriverContextLoader(IDriverRepository drivers, DriverCallerResolver callers, IDateTimeProvider clock)
{
    public async Task<Result<DriverContext>> LoadAsync(Guid driverId, CancellationToken cancellationToken)
    {
        var driver = await drivers.GetAggregateAsync(driverId, cancellationToken);
        if (driver is null)
        {
            return Result.Failure<DriverContext>(DriverErrors.NotFound);
        }

        var caller = await callers.ResolveAsync(cancellationToken);
        return Result.Success(new DriverContext(driver, caller, DriverAccess.Evaluate(driver, caller), clock.UtcNow));
    }

    public async Task<Result<DriverContext>> ForReadAsync(Guid driverId, string permission, CancellationToken cancellationToken)
    {
        var context = await LoadAsync(driverId, cancellationToken);
        return context.IsSuccess && context.Value.Access.RequireRead(permission) is { } error ? Result.Failure<DriverContext>(error) : context;
    }

    public async Task<Result<DriverContext>> ForSelfAsync(Guid driverId, CancellationToken cancellationToken)
    {
        var context = await LoadAsync(driverId, cancellationToken);
        return context.IsSuccess && context.Value.Access.RequireSelf() is { } error ? Result.Failure<DriverContext>(error) : context;
    }

    /// <summary>The caller's own profile: 404 <see cref="DriverErrors.ProfileNotFound"/> when they have none.</summary>
    public async Task<Result<DriverContext>> ForMeAsync(CancellationToken cancellationToken)
    {
        var caller = await callers.ResolveAsync(cancellationToken);
        var driver = await drivers.GetAggregateByUserAsync(caller.UserId, cancellationToken);
        return driver is null
            ? Result.Failure<DriverContext>(DriverErrors.ProfileNotFound)
            : Result.Success(new DriverContext(driver, caller, DriverAccess.Evaluate(driver, caller), clock.UtcNow));
    }
}
