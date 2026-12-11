using Drivers.Domain.Reminders;

namespace Drivers.Application.Abstractions;

public interface ILicenseReminderRepository
{
    /// <summary>The driver's reminders that have not gone out yet (tracked).</summary>
    Task<IReadOnlyList<LicenseExpiryReminder>> ListPendingForDriverAsync(Guid driverId, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid licenseId, ReminderType reminderType, CancellationToken cancellationToken);

    void Add(LicenseExpiryReminder reminder);
}
