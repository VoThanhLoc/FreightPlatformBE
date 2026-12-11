namespace Drivers.Contracts;

/// <summary>
/// Driver eligibility for other modules (future Shipments, Transport): licence validity and verification, licence class
/// against the vehicle, and the affiliation with the organization. It does not check the vehicle itself (use
/// <c>IVehicleEligibilityService</c>) and performs no caller authorization: the calling module decides who may ask about
/// which driver, and must not expose the driver's personal data because of this check.
/// </summary>
public interface IDriverEligibilityService
{
    /// <summary>
    /// The eligibility of the driver, or null when no such driver exists. When <see cref="DriverRequirements.VehicleId"/>
    /// names a vehicle that does not exist, the result is <c>INELIGIBLE</c> with the blocking reason <c>VEHICLE_NOT_FOUND</c>.
    /// </summary>
    Task<DriverEligibilityResult?> CheckAsync(Guid driverId, DriverRequirements requirements, CancellationToken cancellationToken);
}
