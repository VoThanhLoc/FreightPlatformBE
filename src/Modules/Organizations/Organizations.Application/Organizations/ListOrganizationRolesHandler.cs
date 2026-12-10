using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Roles;

namespace Organizations.Application.Organizations;

/// <summary>The organization's roles with their rank and permissions (any active member).</summary>
public sealed class ListOrganizationRolesHandler(OrganizationAccessGuard guard, IOrganizationReadStore readStore)
{
    public async Task<Result<IReadOnlyList<OrganizationRoleDto>>> HandleAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.OrganizationRead, requireActiveOrganization: false, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<IReadOnlyList<OrganizationRoleDto>>(access.Error);
        }

        var roles = await readStore.ListRolesAsync(organizationId, cancellationToken);
        IReadOnlyList<OrganizationRoleDto> result = roles
            .OrderByDescending(r => OrganizationRolePolicy.Ranks.GetValueOrDefault(r.Code))
            .ThenBy(r => r.Code, StringComparer.Ordinal)
            .Select(OrganizationRoleDto.From)
            .ToList();
        return Result.Success(result);
    }
}
