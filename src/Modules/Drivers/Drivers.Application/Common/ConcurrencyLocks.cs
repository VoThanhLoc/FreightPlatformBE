using Drivers.Application.Abstractions;
using Drivers.Domain.Common;

namespace Drivers.Application.Common;

internal static class ConcurrencyLocks
{
    /// <summary>
    /// Reads (or creates) the lock row of a scope and marks it changed in the current unit of work. Call it <b>before</b>
    /// reading the state the decision depends on: of two concurrent decisions on the same scope the second commit then fails
    /// on the row version (or, for a new row, on its primary key) and returns 409 without writing anything, and a decision
    /// that reads the lock after the other committed also reads that one's changes.
    /// </summary>
    public static async Task TouchAsync(IConcurrencyLockRepository locks, ConcurrencyLockScope scope, Guid scopeId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var existing = await locks.GetAsync(scope, scopeId, cancellationToken);
        if (existing is null)
        {
            locks.Add(ConcurrencyLock.Create(scope, scopeId, now));
        }
        else
        {
            existing.Touch(now);
        }
    }
}
