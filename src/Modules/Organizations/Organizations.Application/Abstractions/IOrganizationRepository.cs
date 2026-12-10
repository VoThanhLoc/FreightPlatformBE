using Organizations.Domain.Organizations;

namespace Organizations.Application.Abstractions;

public interface IOrganizationRepository
{
    /// <summary>
    /// Loads the aggregate with its roles and current (active and suspended) members and their role assignments, tracked
    /// for changes. Removed memberships are history and are not loaded.
    /// </summary>
    Task<Organization?> GetAggregateAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>The organization's profile only (no roles or members), not tracked.</summary>
    Task<Organization?> GetProfileAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<bool> CodeExistsAsync(string organizationCode, CancellationToken cancellationToken);

    void Add(Organization organization);
}
