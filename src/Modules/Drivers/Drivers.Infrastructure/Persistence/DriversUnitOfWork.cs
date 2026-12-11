using Drivers.Application.Abstractions;
using Drivers.Domain.Affiliations;
using Drivers.Domain.Drivers;
using Drivers.Domain.Licenses;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Drivers.Infrastructure.Persistence;

internal sealed class DriversUnitOfWork(DriversDbContext context) : IDriversUnitOfWork
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public async Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
    {
        VersionDriversWithChangedChildren();

        try
        {
            // One SaveChanges per use case = one transaction: e.g. an affiliation terminated together with the assignments
            // it ends, their lock rows and audit entries; a licence verified together with the record it supersedes and its
            // reminders.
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
    /// <see cref="Driver"/> is the aggregate root of its licence records and affiliations. Any change to them also updates
    /// the driver row, so its row version rejects a concurrent change decided on a stale aggregate (two renewals verified at
    /// once, an affiliation suspended while it is terminated, ...).
    /// </summary>
    private void VersionDriversWithChangedChildren()
    {
        context.ChangeTracker.DetectChanges();
        var tracker = context.ChangeTracker;
        var changed = new HashSet<Guid>();
        changed.UnionWith(tracker.Entries<DriverLicense>().Where(IsChanged).Select(e => e.Entity.DriverId));
        changed.UnionWith(tracker.Entries<DriverAffiliation>().Where(IsChanged).Select(e => e.Entity.DriverId));

        foreach (var driver in tracker.Entries<Driver>())
        {
            if (driver.State == EntityState.Unchanged && changed.Contains(driver.Entity.Id))
            {
                driver.State = EntityState.Modified;
            }
        }
    }

    private static bool IsChanged(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry) =>
        entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;
}
