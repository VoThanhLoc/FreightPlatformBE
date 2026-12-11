namespace Drivers.Domain.Reminders;

/// <summary>Codes <c>SUPERSEDED</c>, <c>EXPIRED</c>.</summary>
public enum ReminderSuppressionReason
{
    /// <summary>A renewal was verified (or the record otherwise stopped being the verified licence).</summary>
    Superseded = 1,

    /// <summary>The licence expired before the reminder went out: a "15 days left" message would be misleading.</summary>
    Expired = 2,
}
