using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.Application.Common;

/// <summary>The current user's active membership of an organization, with the organization's status.</summary>
public sealed record OrganizationAccess(Guid OrganizationId, OrganizationStatus OrganizationStatus, Guid MemberId, Guid UserId, IReadOnlyList<string> RoleCodes)
{
    public bool Can(string permission) => OrganizationRolePolicy.HasPermission(RoleCodes, permission);
}
