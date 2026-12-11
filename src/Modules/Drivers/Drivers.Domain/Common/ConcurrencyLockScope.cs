namespace Drivers.Domain.Common;

/// <summary>Codes <c>DRIVER</c>, <c>VEHICLE</c>, <c>LICENSE_NUMBER</c>.</summary>
public enum ConcurrencyLockScope
{
    /// <summary>Assignment changes of one driver, and the changes that end them (affiliation ends, deactivation, suspension).</summary>
    Driver = 1,

    /// <summary>Assignment changes of one vehicle.</summary>
    Vehicle = 2,

    /// <summary>Submissions and verifications of licence records carrying one licence number, across drivers.</summary>
    LicenseNumber = 3,
}
