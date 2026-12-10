namespace Vehicles.Domain.Reminders;

/// <summary>Codes: <c>SUPERSEDED</c>, <c>EXPIRED</c>, <c>VEHICLE_DECOMMISSIONED</c>.</summary>
public enum ReminderSuppressionReason
{
    /// <summary>A newer approved inspection replaced the one the reminder was about.</summary>
    Superseded = 1,

    /// <summary>The inspection expired before the reminder went out: a "15 days left" message would be misleading.</summary>
    Expired = 2,

    VehicleDecommissioned = 3,
}
