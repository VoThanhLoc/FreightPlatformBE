using Microsoft.EntityFrameworkCore;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.Infrastructure.Persistence.Repositories;

/// <summary>No-tracking queries for authorization checks and listings.</summary>
internal sealed class OrganizationReadStore(OrganizationsDbContext context) : IOrganizationReadStore
{
    public async Task<OrganizationAccess?> GetAccessAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken)
    {
        var membership = await (
                from member in context.OrganizationMembers.AsNoTracking()
                join organization in context.Organizations.AsNoTracking() on member.OrganizationId equals organization.Id
                where member.OrganizationId == organizationId && member.UserId == userId && member.Status == OrganizationMemberStatus.Active
                select new { MemberId = member.Id, organization.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (membership is null)
        {
            return null;
        }

        var roles = await RoleCodesByMemberAsync([membership.MemberId], cancellationToken);
        return new OrganizationAccess(organizationId, membership.Status, membership.MemberId, userId, roles.GetValueOrDefault(membership.MemberId, []));
    }

    public async Task<PagedResult<UserOrganization>> ListOrganizationsOfUserAsync(Guid userId, OrganizationType? type, PageRequest page, CancellationToken cancellationToken)
    {
        var query =
            from member in context.OrganizationMembers.AsNoTracking()
            join organization in context.Organizations.AsNoTracking() on member.OrganizationId equals organization.Id
            where member.UserId == userId && member.Status == OrganizationMemberStatus.Active
            select new { Organization = organization, MemberId = member.Id };

        if (type is { } organizationType)
        {
            query = query.Where(x => x.Organization.OrganizationType == organizationType);
        }

        var result = await query.OrderBy(x => x.Organization.OrganizationName).ThenBy(x => x.Organization.Id).ToPagedAsync(page, cancellationToken);
        var roles = await RoleCodesByMemberAsync(result.Items.Select(x => x.MemberId).ToList(), cancellationToken);
        return result.Map(x => new UserOrganization(x.Organization, x.MemberId, roles.GetValueOrDefault(x.MemberId, [])));
    }

    /// <remarks>
    /// Case-insensitive whatever the column collation: codes are stored upper-case (<see cref="Organization.NormalizeCode"/>),
    /// so the code prefix is compared upper-case and can use the unique code index; the name is compared with <c>UPPER</c>
    /// on both sides. The name fragment match (<c>LIKE '%…%'</c>) cannot use an index and may scan the organizations table;
    /// no name index exists by design for now. EF Core passes the search as a parameter and escapes LIKE wildcards in it.
    /// </remarks>
    public Task<PagedResult<Organization>> SearchActiveOrganizationsAsync(string search, OrganizationType? type, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(search);
        var upper = search.ToUpperInvariant();
        var query = context.Organizations.AsNoTracking()
            .Where(o => o.Status == OrganizationStatus.Active
                && (o.OrganizationCode.StartsWith(upper) || o.OrganizationName.ToUpper().Contains(upper)));

        if (type is { } organizationType)
        {
            query = query.Where(o => o.OrganizationType == organizationType);
        }

        return query.OrderBy(o => o.OrganizationName).ThenBy(o => o.Id).ToPagedAsync(page, cancellationToken);
    }

    public async Task<PagedResult<MemberSummary>> ListMembersAsync(Guid organizationId, OrganizationMemberStatus? status, string? roleCode, PageRequest page, CancellationToken cancellationToken)
    {
        var query = context.OrganizationMembers.AsNoTracking().Where(m => m.OrganizationId == organizationId);
        query = status is { } memberStatus
            ? query.Where(m => m.Status == memberStatus)
            : query.Where(m => m.Status != OrganizationMemberStatus.Removed);

        if (roleCode is not null)
        {
            query = query.Where(m => context.OrganizationMemberRoles.Any(mr => mr.OrganizationMemberId == m.Id
                && context.OrganizationRoles.Any(r => r.Id == mr.OrganizationRoleId && r.Code == roleCode)));
        }

        var result = await query.OrderBy(m => m.JoinedAt).ThenBy(m => m.Id).ToPagedAsync(page, cancellationToken);
        var roles = await RoleCodesByMemberAsync(result.Items.Select(m => m.Id).ToList(), cancellationToken);
        return result.Map(m => Summary(m, roles.GetValueOrDefault(m.Id, [])));
    }

    public async Task<MemberSummary?> GetMemberAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var member = await context.OrganizationMembers.AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == memberId && m.OrganizationId == organizationId, cancellationToken);
        if (member is null)
        {
            return null;
        }

        var roles = await RoleCodesByMemberAsync([member.Id], cancellationToken);
        return Summary(member, roles.GetValueOrDefault(member.Id, []));
    }

    public async Task<IReadOnlyList<OrganizationRole>> ListRolesAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await context.OrganizationRoles.AsNoTracking().Where(r => r.OrganizationId == organizationId).ToListAsync(cancellationToken);

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> RoleCodesByMemberAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
    {
        if (memberIds.Count == 0)
        {
            return [];
        }

        var rows = await (
                from memberRole in context.OrganizationMemberRoles.AsNoTracking()
                join role in context.OrganizationRoles.AsNoTracking() on memberRole.OrganizationRoleId equals role.Id
                where memberIds.Contains(memberRole.OrganizationMemberId)
                select new { memberRole.OrganizationMemberId, role.Code })
            .ToListAsync(cancellationToken);

        return rows.GroupBy(r => r.OrganizationMemberId).ToDictionary(g => g.Key, g => g.Select(r => r.Code).OrderByRank());
    }

    private static MemberSummary Summary(OrganizationMember member, IReadOnlyList<string> roleCodes) =>
        new(member.Id, member.OrganizationId, member.UserId, member.Status, roleCodes, member.JoinedAt, member.SuspendedAt, member.LeftAt, member.UpdatedAt);
}
