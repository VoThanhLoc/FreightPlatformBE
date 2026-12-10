using Microsoft.EntityFrameworkCore;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Common;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Documents;
using Vehicles.Domain.MasterData;
using Vehicles.Domain.Reminders;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Infrastructure.Persistence.Repositories;

internal sealed class VehicleRepository(VehiclesDbContext context) : IVehicleRepository
{
    /// <summary>The whole aggregate (all ownerships, agreements and inspections: history is part of the invariants).</summary>
    public Task<Vehicle?> GetAggregateAsync(Guid vehicleId, CancellationToken cancellationToken) =>
        context.Vehicles
            .Include(v => v.Ownerships)
            .Include(v => v.OperatingAgreements)
            .Include(v => v.Inspections)
            .AsSplitQuery()
            .SingleOrDefaultAsync(v => v.Id == vehicleId, cancellationToken);

    public Task<bool> LicensePlateInUseAsync(string licensePlate, CancellationToken cancellationToken) =>
        context.Vehicles.AnyAsync(v => v.LicensePlate == licensePlate && v.Status != VehicleStatus.Decommissioned, cancellationToken);

    public void Add(Vehicle vehicle) => context.Vehicles.Add(vehicle);
}

internal sealed class VehicleMasterData(VehiclesDbContext context) : IVehicleMasterData
{
    public async Task<(IReadOnlyList<VehicleType> VehicleTypes, IReadOnlyList<VehicleBodyType> BodyTypes)> GetAllAsync(CancellationToken cancellationToken)
    {
        var types = await context.VehicleTypes.AsNoTracking().Include(t => t.CompatibleBodyTypes).OrderBy(t => t.SortOrder).ThenBy(t => t.Code).ToListAsync(cancellationToken);
        var bodies = await context.VehicleBodyTypes.AsNoTracking().OrderBy(b => b.SortOrder).ThenBy(b => b.Code).ToListAsync(cancellationToken);
        return (types, bodies);
    }
}

internal sealed class VehicleDocumentRepository(VehiclesDbContext context) : IVehicleDocumentRepository
{
    public Task<VehicleDocument?> GetAsync(Guid vehicleId, Guid documentId, CancellationToken cancellationToken) =>
        context.VehicleDocuments.SingleOrDefaultAsync(d => d.VehicleId == vehicleId && d.Id == documentId, cancellationToken);

    public Task<PagedResult<VehicleDocument>> ListAsync(Guid vehicleId, IReadOnlyCollection<VehicleDocumentType>? types, VehicleDocumentStatus? status, PageRequest page, CancellationToken cancellationToken)
    {
        var query = context.VehicleDocuments.AsNoTracking().Where(d => d.VehicleId == vehicleId);
        if (types is not null)
        {
            var typeList = types.ToList();
            query = query.Where(d => typeList.Contains(d.DocumentType));
        }

        if (status is { } statusFilter)
        {
            query = query.Where(d => d.Status == statusFilter);
        }

        return query.OrderByDescending(d => d.CreatedAt).ThenBy(d => d.Id).ToPagedAsync(page, cancellationToken);
    }

    public void Add(VehicleDocument document) => context.VehicleDocuments.Add(document);
}

internal sealed class InspectionReminderRepository(VehiclesDbContext context) : IInspectionReminderRepository
{
    public async Task<IReadOnlyList<InspectionExpiryReminder>> ListPendingForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken) =>
        await context.InspectionExpiryReminders.Where(r => r.VehicleId == vehicleId && r.Status == ReminderStatus.Pending).ToListAsync(cancellationToken);

    public Task<bool> ExistsAsync(Guid inspectionId, ReminderType reminderType, CancellationToken cancellationToken) =>
        context.InspectionExpiryReminders.AnyAsync(r => r.InspectionId == inspectionId && r.ReminderType == reminderType, cancellationToken);

    public void Add(InspectionExpiryReminder reminder) => context.InspectionExpiryReminders.Add(reminder);
}

/// <summary>Audit entries are saved in the same transaction as the change they describe.</summary>
internal sealed class VehicleAuditLog(VehiclesDbContext context) : IVehicleAuditLog
{
    public void Add(VehicleAuditEntry entry) => context.VehicleAuditEntries.Add(entry);
}
