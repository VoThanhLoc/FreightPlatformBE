namespace Vehicles.Domain.Reminders;

/// <summary>
/// <c>Pending → Dispatched | Suppressed | Failed</c>. A reminder is handed to the notification channel at most once
/// (<see cref="Dispatched"/>); <see cref="Suppressed"/> means it became obsolete or misleading before it was due.
/// </summary>
public enum ReminderStatus
{
    Pending = 1,
    Dispatched = 2,
    Suppressed = 3,

    /// <summary>Gave up after <see cref="InspectionExpiryReminder.MaxAttempts"/> failed hand-over attempts.</summary>
    Failed = 4,
}
