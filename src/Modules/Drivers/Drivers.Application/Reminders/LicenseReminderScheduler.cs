using Drivers.Application.Abstractions;
using Drivers.Domain.Drivers;
using Drivers.Domain.Reminders;

namespace Drivers.Application.Reminders;

/// <summary>
/// Keeps the licence-expiry reminders of a driver in step with their verified licences. Called in the same unit of work as
/// the change that affects them (a licence verified, rejected or superseded), never on reads.
/// </summary>
internal static class LicenseReminderScheduler
{
    /// <summary>
    /// Suppresses pending reminders of licence records that are no longer verified (superseded by a renewal), and schedules
    /// one reminder for each verified licence with an expiry that has none yet. Idempotent: running it twice changes
    /// nothing; a concurrent duplicate is rejected by the unique index on (licence, reminder type).
    /// </summary>
    public static async Task RescheduleAsync(ILicenseReminderRepository reminders, Driver driver, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var verified = driver.Licenses.Where(l => l.IsVerified).ToList();
        foreach (var reminder in await reminders.ListPendingForDriverAsync(driver.Id, cancellationToken))
        {
            if (verified.All(l => l.Id != reminder.LicenseId))
            {
                reminder.Suppress(ReminderSuppressionReason.Superseded, now);
            }
        }

        foreach (var license in verified)
        {
            if (!await reminders.ExistsAsync(license.Id, ReminderType.LicenseExpiring, cancellationToken)
                && LicenseExpiryReminder.ScheduleFor(license, now) is { } scheduled)
            {
                reminders.Add(scheduled);
            }
        }
    }
}
