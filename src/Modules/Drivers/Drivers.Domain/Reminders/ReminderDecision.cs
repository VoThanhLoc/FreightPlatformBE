namespace Drivers.Domain.Reminders;

public sealed record ReminderDecision(ReminderAction Action, ReminderSuppressionReason? Reason = null);
