using Vehicles.Application.Abstractions;
using Vehicles.Domain.Reminders;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Reminders;

/// <summary>
/// Keeps the inspection-expiry reminders of a vehicle in step with its current inspection. Called in the same unit of work
/// as the change that affects them (an inspection approved, a vehicle decommissioned), never on reads.
/// </summary>
internal static class InspectionReminderScheduler
{
    /// <summary>
    /// Suppresses pending reminders of inspections that are no longer current, and schedules one reminder for the current
    /// inspection if it is valid and has none yet. Idempotent: running it twice changes nothing; a concurrent duplicate is
    /// rejected by the unique index on (inspection, reminder type).
    /// </summary>
    public static async Task RescheduleAsync(IInspectionReminderRepository reminders, Vehicle vehicle, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var current = vehicle.CurrentInspection;
        foreach (var reminder in await reminders.ListPendingForVehicleAsync(vehicle.Id, cancellationToken))
        {
            if (reminder.InspectionId != current?.Id)
            {
                reminder.Suppress(ReminderSuppressionReason.Superseded, now);
            }
        }

        if (current is not null
            && !await reminders.ExistsAsync(current.Id, ReminderType.InspectionExpiring, cancellationToken)
            && InspectionExpiryReminder.ScheduleFor(current, now) is { } scheduled)
        {
            reminders.Add(scheduled);
        }
    }

    public static async Task SuppressAllAsync(IInspectionReminderRepository reminders, Guid vehicleId, ReminderSuppressionReason reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var reminder in await reminders.ListPendingForVehicleAsync(vehicleId, cancellationToken))
        {
            reminder.Suppress(reason, now);
        }
    }
}
