namespace Vehicles.Domain.Reminders;

/// <summary>What a reminder processor must do with a reminder at a given instant.</summary>
public enum ReminderAction
{
    /// <summary>Nothing (already dispatched, suppressed or failed).</summary>
    None = 0,

    /// <summary>Not due yet, or waiting for its next retry.</summary>
    Wait = 1,

    /// <summary>Hand it to the notification channel now.</summary>
    Dispatch = 2,

    /// <summary>Obsolete or misleading: mark it suppressed with <see cref="ReminderDecision.Reason"/>.</summary>
    Suppress = 3,
}

public sealed record ReminderDecision(ReminderAction Action, ReminderSuppressionReason? Reason = null);
