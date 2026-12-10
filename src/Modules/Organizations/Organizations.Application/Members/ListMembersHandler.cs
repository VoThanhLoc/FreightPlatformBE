using BuildingBlocks.Application.Results;
using Identity.Contracts;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Common;
using Organizations.Domain.Members;
using Organizations.Domain.Roles;

namespace Organizations.Application.Members;

/// <summary>
/// Members of an organization (ORGANIZATIONS.MEMBER.READ). Filters: status (ACTIVE, SUSPENDED, REMOVED; default current
/// members) and role code. Display names come from Identity's public directory.
/// </summary>
public sealed class ListMembersHandler(OrganizationAccessGuard guard, IOrganizationReadStore readStore, IUserDirectory users)
{
    public async Task<Result<PagedResult<OrganizationMemberDto>>> HandleAsync(Guid organizationId, string? status, string? role, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.MemberRead, requireActiveOrganization: false, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<PagedResult<OrganizationMemberDto>>(access.Error);
        }

        OrganizationMemberStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!EnumCode.TryParse<OrganizationMemberStatus>(status, out var parsed))
            {
                return Result.Failure<PagedResult<OrganizationMemberDto>>(OrganizationErrors.MemberStatusInvalid);
            }

            statusFilter = parsed;
        }

        string? roleFilter = null;
        if (!string.IsNullOrWhiteSpace(role))
        {
            roleFilter = role.Trim().ToUpperInvariant();
            if (!OrganizationRoleCodes.All.Contains(roleFilter))
            {
                return Result.Failure<PagedResult<OrganizationMemberDto>>(OrganizationErrors.RoleUnknown);
            }
        }

        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<OrganizationMemberDto>>(paging.Error);
        }

        var members = await readStore.ListMembersAsync(organizationId, statusFilter, roleFilter, paging.Value, cancellationToken);
        var names = await users.GetFullNamesAsync(members.Items.Select(m => m.UserId).ToList(), cancellationToken);
        return Result.Success(members.Map(m => OrganizationMemberDto.From(m, names.GetValueOrDefault(m.UserId))));
    }
}
