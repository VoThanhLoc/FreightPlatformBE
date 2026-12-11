using Drivers.Domain.LicenseClasses;

namespace Drivers.Domain.Eligibility;

/// <summary>What other modules report about the driver's context, gathered by the application layer.</summary>
/// <param name="AccountActive">Identity: whether the driver's account is active.</param>
/// <param name="Organization">The organization to drive for, when the check is for one.</param>
/// <param name="Vehicle">The vehicle to drive, when the check is for one and it exists.</param>
/// <param name="VehicleNotFound">The check names a vehicle that Vehicles does not know: blocking, never silently ignored.</param>
public sealed record DriverEligibilityFacts(bool AccountActive, OrganizationFacts? Organization, VehicleProfile? Vehicle, bool VehicleNotFound = false);
