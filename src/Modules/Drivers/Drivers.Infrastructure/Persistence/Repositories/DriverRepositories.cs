using Drivers.Application.Abstractions;
using Drivers.Application.Common;
using Drivers.Domain.Assignments;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;
using Drivers.Domain.Documents;
using Drivers.Domain.Drivers;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Licenses;
using Drivers.Domain.Reminders;
using Microsoft.EntityFrameworkCore;

namespace Drivers.Infrastructure.Persistence.Repositories;

internal sealed class DriverRepository(DriversDbContext context) : IDriverRepository
{
    public Task<Driver?> GetAggregateAsync(Guid driverId, CancellationToken cancellationToken) =>
        Aggregates().SingleOrDefaultAsync(d => d.Id == driverId, cancellationToken);

    public Task<Driver?> GetAggregateByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Aggregates().SingleOrDefaultAsync(d => d.UserId == userId, cancellationToken);

    public Task<Driver?> GetAggregateByAffiliationAsync(Guid affiliationId, CancellationToken cancellationToken) =>
        Aggregates().SingleOrDefaultAsync(d => d.Affiliations.Any(a => a.Id == affiliationId), cancellationToken);

    public Task<bool> LicenseNumberHeldByAnotherDriverAsync(string licenseNumber, Guid driverId, IReadOnlyCollection<LicenseStatus> statuses, CancellationToken cancellationToken)
    {
        var statusList = statuses.ToList();
        return context.DriverLicenses.AnyAsync(l => l.LicenseNumber == licenseNumber && l.DriverId != driverId && statusList.Contains(l.Status), cancellationToken);
    }

    public void Add(Driver driver) => context.Drivers.Add(driver);

    /// <summary>The whole aggregate (all licence records and affiliations: history is part of the invariants).</summary>
    private IQueryable<Driver> Aggregates() =>
        context.Drivers.Include(d => d.Licenses).Include(d => d.Affiliations).AsSplitQuery();
}

internal sealed class LicenseClassCatalogStore(DriversDbContext context) : ILicenseClassCatalog
{
    public async Task<IReadOnlyList<LicenseClass>> GetAllAsync(CancellationToken cancellationToken) =>
        await context.LicenseClasses.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Code).ToListAsync(cancellationToken);
}

internal sealed class DriverDocumentRepository(DriversDbContext context) : IDriverDocumentRepository
{
    public Task<DriverDocument?> GetAsync(Guid driverId, Guid documentId, CancellationToken cancellationToken) =>
        context.DriverDocuments.SingleOrDefaultAsync(d => d.DriverId == driverId && d.Id == documentId, cancellationToken);

    public Task<PagedResult<DriverDocument>> ListAsync(Guid driverId, IReadOnlyCollection<DriverDocumentType> types, DriverDocumentStatus? status, PageRequest page, CancellationToken cancellationToken)
    {
        var typeList = types.ToList();
        var query = context.DriverDocuments.AsNoTracking().Where(d => d.DriverId == driverId && typeList.Contains(d.DocumentType));
        if (status is { } statusFilter)
        {
            query = query.Where(d => d.Status == statusFilter);
        }

        return query.OrderByDescending(d => d.CreatedAt).ThenBy(d => d.Id).ToPagedAsync(page, cancellationToken);
    }

    public void Add(DriverDocument document) => context.DriverDocuments.Add(document);
}

internal sealed class AssignmentRepository(DriversDbContext context) : IAssignmentRepository
{
    public Task<DriverVehicleAssignment?> GetAsync(Guid assignmentId, CancellationToken cancellationToken) =>
        context.DriverVehicleAssignments.SingleOrDefaultAsync(a => a.Id == assignmentId, cancellationToken);

    public async Task<IReadOnlyList<DriverVehicleAssignment>> ListActiveForDriverAsync(Guid driverId, CancellationToken cancellationToken) =>
        await context.DriverVehicleAssignments.Where(a => a.DriverId == driverId && a.Status == AssignmentStatus.Active).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DriverVehicleAssignment>> ListActiveForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken) =>
        await context.DriverVehicleAssignments.Where(a => a.VehicleId == vehicleId && a.Status == AssignmentStatus.Active).ToListAsync(cancellationToken);

    public void Add(DriverVehicleAssignment assignment) => context.DriverVehicleAssignments.Add(assignment);
}

internal sealed class ConcurrencyLockRepository(DriversDbContext context) : IConcurrencyLockRepository
{
    public Task<ConcurrencyLock?> GetAsync(ConcurrencyLockScope scope, Guid scopeId, CancellationToken cancellationToken) =>
        context.ConcurrencyLocks.SingleOrDefaultAsync(l => l.Scope == scope && l.ScopeId == scopeId, cancellationToken);

    public void Add(ConcurrencyLock concurrencyLock) => context.ConcurrencyLocks.Add(concurrencyLock);
}

internal sealed class LicenseReminderRepository(DriversDbContext context) : ILicenseReminderRepository
{
    public async Task<IReadOnlyList<LicenseExpiryReminder>> ListPendingForDriverAsync(Guid driverId, CancellationToken cancellationToken) =>
        await context.LicenseExpiryReminders.Where(r => r.DriverId == driverId && r.Status == ReminderStatus.Pending).ToListAsync(cancellationToken);

    public Task<bool> ExistsAsync(Guid licenseId, ReminderType reminderType, CancellationToken cancellationToken) =>
        context.LicenseExpiryReminders.AnyAsync(r => r.LicenseId == licenseId && r.ReminderType == reminderType, cancellationToken);

    public void Add(LicenseExpiryReminder reminder) => context.LicenseExpiryReminders.Add(reminder);
}

/// <summary>Audit entries are saved in the same transaction as the change they describe.</summary>
internal sealed class DriverAuditLog(DriversDbContext context) : IDriverAuditLog
{
    public void Add(DriverAuditEntry entry) => context.DriverAuditEntries.Add(entry);
}
