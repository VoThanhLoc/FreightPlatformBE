namespace Drivers.Domain.Reminders;

/// <summary><c>PENDING → DISPATCHED | SUPPRESSED | FAILED</c>.</summary>
public enum ReminderStatus
{
    Pending = 1,
    Dispatched = 2,
    Suppressed = 3,
    Failed = 4,
}
