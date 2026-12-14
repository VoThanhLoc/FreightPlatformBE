using BuildingBlocks.Application.Results;
using BuildingBlocks.Contracts;
using Vehicles.Application.Access;
using Vehicles.Application.Common;
using Vehicles.Contracts;

namespace Vehicles.Application.Agreements;

/// <summary>
/// Implements <see cref="IVehicleAgreementAuthorization"/> with the same check as <see cref="AgreementHandler.CreateAsync"/>
/// (<see cref="VehicleContextLoader.ForManagerChangeAsync"/> with <see cref="VehiclePermissions.AgreementManage"/>), so the
/// two can never disagree about who may manage a vehicle's agreements.
/// </summary>
public sealed class AgreementManagementAuthorization(VehicleContextLoader loader) : IVehicleAgreementAuthorization
{
    public async Task<ResourceAccessResult> AuthorizeAgreementManagementAsync(Guid vehicleId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForManagerChangeAsync(vehicleId, VehiclePermissions.AgreementManage, cancellationToken);
        return loaded.IsSuccess ? ResourceAccessResult.Allowed : Denied(loaded.Error);
    }

    private static ResourceAccessResult Denied(Error error) => error.Type switch
    {
        ErrorType.NotFound => ResourceAccessResult.Denied(ResourceAccessOutcome.NotFound, error.Code, error.Message),
        ErrorType.Forbidden => ResourceAccessResult.Denied(ResourceAccessOutcome.Forbidden, error.Code, error.Message),
        ErrorType.Failure => ResourceAccessResult.Denied(ResourceAccessOutcome.Rejected, error.Code, error.Message),
        _ => throw new InvalidOperationException($"Unexpected access error type {error.Type} ({error.Code})."),
    };
}
