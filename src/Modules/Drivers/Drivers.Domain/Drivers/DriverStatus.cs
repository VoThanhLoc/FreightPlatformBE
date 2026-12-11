namespace Drivers.Domain.Drivers;

/// <summary>
/// <c>ACTIVE</c> ⇄ <c>INACTIVE</c> (the driver stops or resumes driving), <c>ACTIVE | INACTIVE</c> ⇄ <c>SUSPENDED</c>
/// (a platform operator). Only an active driver can be assigned to a vehicle.
/// </summary>
public enum DriverStatus
{
    Active = 1,
    Inactive = 2,
    Suspended = 3,
}
