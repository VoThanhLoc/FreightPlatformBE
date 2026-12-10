using Microsoft.EntityFrameworkCore;
using Organizations.Contracts;
using Organizations.Domain.Common;
using Organizations.Domain.Members;

namespace Organizations.Infrastructure.Persistence.Repositories;

/// <summary>Implements the public <see cref="IOrganizationDirectory"/> contract with read-only projections (no tracking).</summary>
internal sealed class OrganizationDirectory(OrganizationsDbContext context) : IOrganizationDirectory
{
    /// <summary>Safety cap; a user is a member of a handful of organizations.</summary>
    private const int MaxMemberships = 500;

    public async Task<OrganizationInfo?> GetOrganizationAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var organization = await context.Organizations.AsNoTracking()
            .Where(o => o.Id == organizationId)
            .Select(o => new { o.Id, o.OrganizationCode, o.OrganizationName, o.OrganizationType, o.Status })
            .SingleOrDefaultAsync(cancellationToken);

        return organization is null
            ? null
            : new OrganizationInfo(organization.Id, organization.OrganizationCode, organization.OrganizationName, EnumCode.ToCode(organization.OrganizationType), EnumCode.ToCode(organization.Status));
    }

    public async Task<IReadOnlyList<OrganizationMembershipInfo>> ListActiveMembershipsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var memberships = await (
                from member in context.OrganizationMembers.AsNoTracking()
                join organization in context.Organizations.AsNoTracking() on member.OrganizationId equals organization.Id
                where member.UserId == userId && member.Status == OrganizationMemberStatus.Active
                orderby organization.Id
                select new { MemberId = member.Id, member.OrganizationId, organization.OrganizationType, organization.Status })
            .Take(MaxMemberships)
            .ToListAsync(cancellationToken);

        if (memberships.Count == 0)
        {
            return [];
        }

        var memberIds = memberships.Select(m => m.MemberId).ToList();
        var roles = await (
                from memberRole in context.OrganizationMemberRoles.AsNoTracking()
                join role in context.OrganizationRoles.AsNoTracking() on memberRole.OrganizationRoleId equals role.Id
                where memberIds.Contains(memberRole.OrganizationMemberId)
                select new { memberRole.OrganizationMemberId, role.Code })
            .ToListAsync(cancellationToken);
        var rolesByMember = roles.GroupBy(r => r.OrganizationMemberId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(r => r.Code).Order(StringComparer.Ordinal).ToList());

        return memberships
            .Select(m => new OrganizationMembershipInfo(m.OrganizationId, EnumCode.ToCode(m.OrganizationType), EnumCode.ToCode(m.Status), rolesByMember.GetValueOrDefault(m.MemberId, [])))
            .ToList();
    }
}
