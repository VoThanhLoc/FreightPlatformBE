using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Vehicles.Application.Abstractions;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.Ownerships;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Infrastructure.Persistence;

internal sealed class VehiclesUnitOfWork(VehiclesDbContext context) : IVehiclesUnitOfWork
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public async Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
    {
        VersionVehiclesWithChangedChildren();

        try
        {
            // One SaveChanges per use case = one transaction: e.g. the vehicle with its first ownership claim and audit
            // entries, or a verified transfer that ends the previous ownership.
            await context.SaveChangesAsync(cancellationToken);
            return SaveOutcome.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            return SaveOutcome.ConcurrencyConflict;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return SaveOutcome.UniqueConstraintViolation;
        }
    }

    /// <summary>
    /// <see cref="Vehicle"/> is the aggregate root of its ownerships, operating agreements and inspections. Any change to
    /// them also updates the vehicle row, so its row version rejects a concurrent change decided on a stale aggregate
    /// (two conflicting agreements submitted at once, a transfer verified while another is withdrawn, ...).
    /// </summary>
    private void VersionVehiclesWithChangedChildren()
    {
        context.ChangeTracker.DetectChanges();
        var tracker = context.ChangeTracker;
        var changed = new HashSet<Guid>();
        changed.UnionWith(tracker.Entries<VehicleOwnership>().Where(IsChanged).Select(e => e.Entity.VehicleId));
        changed.UnionWith(tracker.Entries<VehicleOperatingAgreement>().Where(IsChanged).Select(e => e.Entity.VehicleId));
        changed.UnionWith(tracker.Entries<VehicleInspection>().Where(IsChanged).Select(e => e.Entity.VehicleId));

        foreach (var vehicle in tracker.Entries<Vehicle>())
        {
            if (vehicle.State == EntityState.Unchanged && changed.Contains(vehicle.Entity.Id))
            {
                vehicle.State = EntityState.Modified;
            }
        }
    }

    private static bool IsChanged(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry) =>
        entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;
}
