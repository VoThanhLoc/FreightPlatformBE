using Organizations.Application.Common;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.Application.Abstractions;

/// <summary>Read-only queries (no tracking) used for authorization checks and listings.</summary>
public interface IOrganizationReadStore
{
    /// <summary>
    /// The user's access to the organization: only when the organization exists and the user has an <b>active</b>
    /// membership; otherwise null. One query, used by every organization-scoped request.
    /// </summary>
    Task<OrganizationAccess?> GetAccessAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Organizations in which the user has an active membership, by name.</summary>
    Task<PagedResult<UserOrganization>> ListOrganizationsOfUserAsync(Guid userId, OrganizationType? type, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// <b>Active</b> organizations whose code starts with, or whose name contains, <paramref name="search"/> (case-insensitive;
    /// already trimmed and length-checked), optionally of one type, by name then id. Regardless of membership.
    /// </summary>
    Task<PagedResult<Organization>> SearchActiveOrganizationsAsync(string search, OrganizationType? type, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// Members of the organization, by join date. Without a status filter, current (active and suspended) members only;
    /// removed memberships are listed only when filtering by the removed status.
    /// </summary>
    Task<PagedResult<MemberSummary>> ListMembersAsync(Guid organizationId, OrganizationMemberStatus? status, string? roleCode, PageRequest page, CancellationToken cancellationToken);

    /// <summary>A membership of the organization in any status (removed memberships are history).</summary>
    Task<MemberSummary?> GetMemberAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken);

    Task<IReadOnlyList<OrganizationRole>> ListRolesAsync(Guid organizationId, CancellationToken cancellationToken);
}
