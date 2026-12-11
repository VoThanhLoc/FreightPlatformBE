using Drivers.Contracts;
using Drivers.Domain.Drivers;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Reminders;

namespace Drivers.Application.Reminders;

/// <summary>
/// Builds the integration event a future reminder processor hands to the notification channel. Null when the licence record
/// no longer exists on the driver. Carries no licence number.
/// </summary>
public static class LicenseReminderEvents
{
    public static DriverLicenseExpiringIntegrationEvent? Create(LicenseExpiryReminder reminder, Driver driver, IReadOnlyDictionary<Guid, LicenseClass> classes, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reminder);
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(classes);
        if (driver.Id != reminder.DriverId)
        {
            throw new ArgumentException("The reminder belongs to another driver.", nameof(driver));
        }

        if (driver.FindLicenseOrNull(reminder.LicenseId) is not { ExpiresOn: { } expiresOn } license)
        {
            return null;
        }

        return new DriverLicenseExpiringIntegrationEvent(reminder.Id, now)
        {
            DriverId = driver.Id,
            UserId = driver.UserId,
            LicenseId = license.Id,
            LicenseClass = classes.TryGetValue(license.LicenseClassId, out var licenseClass) ? licenseClass.Code : string.Empty,
            ExpiresOn = expiresOn,
            DaysUntilExpiry = reminder.DaysUntilExpiry(now),
        };
    }
}
