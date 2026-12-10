using Vehicles.Domain.Reminders;

namespace Vehicles.Application.Abstractions;

public interface IInspectionReminderRepository
{
    /// <summary>The vehicle's reminders that have not gone out yet (tracked).</summary>
    Task<IReadOnlyList<InspectionExpiryReminder>> ListPendingForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid inspectionId, ReminderType reminderType, CancellationToken cancellationToken);

    void Add(InspectionExpiryReminder reminder);
}
