namespace Vehicles.Contracts;

/// <summary>
/// Vehicle eligibility for other modules (future Shipments, Transport). Evaluates the vehicle's own state only: verified
/// ownership, an operating agreement in effect, a currently valid approved inspection and the specification against the
/// requirements. It performs no caller authorization: the calling module decides who may ask about which vehicle, and it
/// must not expose the vehicle's private data (documents, owner) because of this check.
/// </summary>
public interface IVehicleEligibilityService
{
    /// <summary>The eligibility of the vehicle, or null when no such vehicle exists.</summary>
    Task<VehicleEligibilityResult?> CheckAsync(Guid vehicleId, VehicleRequirements requirements, CancellationToken cancellationToken);
}
