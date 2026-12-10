using BuildingBlocks.Application.Results;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.Application.Common;

/// <summary>
/// The same rules as <see cref="OrganizationAccessGuard"/>, evaluated on a loaded (tracked) aggregate. Used by changes to
/// memberships and roles: the actor's roles are read from the very state that will be committed, and the organization's
/// row version makes the commit fail if that state changed concurrently (for example the actor was demoted meanwhile).
/// </summary>
internal static class AggregateAuthorization
{
    public static Result<OrganizationMember> Authorize(Organization organization, Guid userId, string permission)
    {
        if (organization.FindMembershipOf(userId) is not { IsActive: true } actor)
        {
            return Result.Failure<OrganizationMember>(OrganizationErrors.NotFound);
        }

        if (!OrganizationRolePolicy.HasPermission(organization.RoleCodesOf(actor), permission))
        {
            return Result.Failure<OrganizationMember>(OrganizationErrors.Forbidden);
        }

        if (!organization.IsActive)
        {
            return Result.Failure<OrganizationMember>(OrganizationErrors.NotActive);
        }

        return Result.Success(actor);
    }

    /// <summary>
    /// Privilege checks for changing another member: never oneself, and only members ranked below the actor.
    /// </summary>
    public static Error? CheckCanManage(Organization organization, OrganizationMember actor, OrganizationMember target)
    {
        if (actor.Id == target.Id)
        {
            return OrganizationErrors.CannotManageSelf;
        }

        return OrganizationRolePolicy.CanManage(organization.RoleCodesOf(actor), organization.RoleCodesOf(target))
            ? null
            : OrganizationErrors.MemberNotManageable;
    }
}
