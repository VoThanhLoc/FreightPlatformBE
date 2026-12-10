using Microsoft.EntityFrameworkCore;
using Organizations.Application.Abstractions;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;

namespace Organizations.Infrastructure.Persistence.Repositories;

internal sealed class OrganizationRepository(OrganizationsDbContext context) : IOrganizationRepository
{
    /// <summary>The aggregate as it will be changed: roles plus current (non-removed) members with their roles. Removed
    /// memberships are history and are not loaded.</summary>
    public Task<Organization?> GetAggregateAsync(Guid organizationId, CancellationToken cancellationToken) =>
        context.Organizations
            .Include(o => o.Roles)
            .Include(o => o.Members.Where(m => m.Status != OrganizationMemberStatus.Removed))
            .ThenInclude(m => m.Roles)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.Id == organizationId, cancellationToken);

    public Task<Organization?> GetProfileAsync(Guid organizationId, CancellationToken cancellationToken) =>
        context.Organizations.AsNoTracking().SingleOrDefaultAsync(o => o.Id == organizationId, cancellationToken);

    public Task<bool> CodeExistsAsync(string organizationCode, CancellationToken cancellationToken) =>
        context.Organizations.AnyAsync(o => o.OrganizationCode == organizationCode, cancellationToken);

    public void Add(Organization organization) => context.Organizations.Add(organization);
}
