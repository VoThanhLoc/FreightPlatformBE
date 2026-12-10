using Vehicles.Contracts;
using Vehicles.Domain.Common;
using Vehicles.Domain.Reminders;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Reminders;

/// <summary>
/// Builds the integration event a reminder processor hands to the notification channel. The owner is resolved when the
/// reminder goes out (ownership may have changed since scheduling). Null when the vehicle has no verified owner: there is
/// nobody to notify.
/// </summary>
public static class InspectionReminderEvents
{
    public static VehicleInspectionExpiringIntegrationEvent? Create(InspectionExpiryReminder reminder, Vehicle vehicle, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reminder);
        ArgumentNullException.ThrowIfNull(vehicle);
        if (vehicle.Id != reminder.VehicleId)
        {
            throw new ArgumentException("The reminder belongs to another vehicle.", nameof(vehicle));
        }

        if (vehicle.VerifiedOwnership?.Owner is not { } owner)
        {
            return null;
        }

        return new VehicleInspectionExpiringIntegrationEvent(reminder.Id, now)
        {
            VehicleId = vehicle.Id,
            LicensePlate = vehicle.LicensePlate,
            InspectionId = reminder.InspectionId,
            ExpiresAt = reminder.InspectionExpiresAt,
            DaysUntilExpiry = reminder.DaysUntilExpiry(now),
            OwnerType = EnumCode.ToCode(owner.Type),
            OwnerId = owner.Id,
        };
    }
}
