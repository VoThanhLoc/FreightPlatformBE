namespace Drivers.Contracts;

/// <summary>What the driver is checked for. Null means "not part of this check".</summary>
/// <param name="OrganizationId">The organization the driver would drive for: an active affiliation and DRIVER membership are required.</param>
/// <param name="VehicleId">The vehicle the driver would drive: a valid licence class must cover it.</param>
public sealed record DriverRequirements(Guid? OrganizationId = null, Guid? VehicleId = null);
