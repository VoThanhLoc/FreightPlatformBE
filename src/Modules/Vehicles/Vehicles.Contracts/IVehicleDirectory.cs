namespace Vehicles.Contracts;

/// <summary>
/// Read-only facts about a vehicle for other modules (Drivers: who may assign a driver to it, and which licence class it
/// needs). Exposes no licence plate, documents or ownership history. Performs no caller authorization: the calling module
/// decides who may act on which vehicle, using <see cref="VehicleFacts.VerifiedOwner"/> and
/// <see cref="VehicleFacts.AuthorizedOperators"/>.
/// </summary>
public interface IVehicleDirectory
{
    /// <summary>The vehicle's facts as of now, or null when no such vehicle exists.</summary>
    Task<VehicleFacts?> GetVehicleFactsAsync(Guid vehicleId, CancellationToken cancellationToken);
}
