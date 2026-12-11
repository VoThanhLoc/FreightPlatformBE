namespace Drivers.Domain.Reminders;

/// <summary>What a reminder processor must do with a reminder at a given instant.</summary>
public enum ReminderAction
{
    None = 0,
    Wait = 1,
    Dispatch = 2,
    Suppress = 3,
}
