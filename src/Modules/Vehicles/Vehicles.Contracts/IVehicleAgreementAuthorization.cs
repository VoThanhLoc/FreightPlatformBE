using BuildingBlocks.Contracts;

namespace Vehicles.Contracts;

/// <summary>
/// Whether the current user may manage operating agreements of a vehicle: exactly the check of creating one (the caller
/// acts for the vehicle's managing party, which grants <c>VEHICLES.AGREEMENT.MANAGE</c> and is active). Used by the host
/// to scope lookups that only serve agreement creation. Denials keep the Vehicles semantics: <c>Vehicle.NotFound</c>
/// (unknown, or no relation: vehicle ids cannot be probed), <c>Vehicle.Forbidden</c>, <c>Vehicle.PartyNotActive</c>.
/// </summary>
public interface IVehicleAgreementAuthorization
{
    Task<ResourceAccessResult> AuthorizeAgreementManagementAsync(Guid vehicleId, CancellationToken cancellationToken);
}
