using Drivers.Domain.Common;

namespace Drivers.Application.Abstractions;

public interface IConcurrencyLockRepository
{
    /// <summary>The lock row of a scope, tracked; null when none exists yet.</summary>
    Task<ConcurrencyLock?> GetAsync(ConcurrencyLockScope scope, Guid scopeId, CancellationToken cancellationToken);

    void Add(ConcurrencyLock concurrencyLock);
}
