using BuildingBlocks.Application.Results;
using Identity.Contracts;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Roles;

namespace Organizations.Application.Members;

/// <summary>One membership: members with ORGANIZATIONS.MEMBER.READ may read any member; every active member may read their own.</summary>
public sealed class GetMemberHandler(OrganizationAccessGuard guard, IOrganizationReadStore readStore, IUserDirectory users)
{
    public async Task<Result<OrganizationMemberDto>> HandleAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, permission: null, requireActiveOrganization: false, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<OrganizationMemberDto>(access.Error);
        }

        if (access.Value.MemberId != memberId && !access.Value.Can(OrganizationPermissions.MemberRead))
        {
            return Result.Failure<OrganizationMemberDto>(OrganizationErrors.Forbidden);
        }

        var member = await readStore.GetMemberAsync(organizationId, memberId, cancellationToken);
        if (member is null)
        {
            return Result.Failure<OrganizationMemberDto>(OrganizationErrors.MemberNotFound);
        }

        var names = await users.GetFullNamesAsync([member.UserId], cancellationToken);
        return Result.Success(OrganizationMemberDto.From(member, names.GetValueOrDefault(member.UserId)));
    }
}
