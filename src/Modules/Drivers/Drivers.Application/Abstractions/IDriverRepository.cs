using Drivers.Domain.Drivers;
using Drivers.Domain.Licenses;

namespace Drivers.Application.Abstractions;

public interface IDriverRepository
{
    /// <summary>The whole aggregate (all licence records and affiliations: history is part of the invariants), tracked.</summary>
    Task<Driver?> GetAggregateAsync(Guid driverId, CancellationToken cancellationToken);

    Task<Driver?> GetAggregateByUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The aggregate owning the affiliation, tracked.</summary>
    Task<Driver?> GetAggregateByAffiliationAsync(Guid affiliationId, CancellationToken cancellationToken);

    /// <summary>
    /// Whether a driver other than <paramref name="driverId"/> has a record of <paramref name="licenseNumber"/> in one of
    /// <paramref name="statuses"/>. Callers hold the licence-number lock (<c>ConcurrencyLockScope.LicenseNumber</c>) first.
    /// </summary>
    Task<bool> LicenseNumberHeldByAnotherDriverAsync(string licenseNumber, Guid driverId, IReadOnlyCollection<LicenseStatus> statuses, CancellationToken cancellationToken);

    void Add(Driver driver);
}
