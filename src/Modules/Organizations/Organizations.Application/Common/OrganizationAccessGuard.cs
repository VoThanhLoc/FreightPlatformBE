using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Domain.Organizations;

namespace Organizations.Application.Common;

/// <summary>
/// Organization-scoped authorization for use cases that do not load the organization aggregate. The user comes from the
/// validated access token (<see cref="ICurrentUser"/>), never from the request, and access is evaluated against that user's
/// active membership of the organization in the URL, so changing the id cannot reach another organization.
/// <list type="number">
/// <item>No active membership (or no such organization): <see cref="OrganizationErrors.NotFound"/> (404), so organization ids cannot be probed.</item>
/// <item>Membership without the permission: <see cref="OrganizationErrors.Forbidden"/> (403).</item>
/// <item>A change to a suspended or closed organization: <see cref="OrganizationErrors.NotActive"/> (422).</item>
/// </list>
/// </summary>
public sealed class OrganizationAccessGuard(IOrganizationReadStore readStore, ICurrentUser currentUser)
{
    public Guid CurrentUserId => currentUser.UserId
        ?? throw new InvalidOperationException("Organization use cases require an authenticated user.");

    /// <param name="permission">Required permission, or null for any active member.</param>
    /// <param name="requireActiveOrganization">True for changes: the organization must be active.</param>
    public async Task<Result<OrganizationAccess>> RequireAsync(Guid organizationId, string? permission, bool requireActiveOrganization, CancellationToken cancellationToken)
    {
        var access = await readStore.GetAccessAsync(organizationId, CurrentUserId, cancellationToken);
        if (access is null)
        {
            return Result.Failure<OrganizationAccess>(OrganizationErrors.NotFound);
        }

        if (permission is not null && !access.Can(permission))
        {
            return Result.Failure<OrganizationAccess>(OrganizationErrors.Forbidden);
        }

        if (requireActiveOrganization && access.OrganizationStatus != OrganizationStatus.Active)
        {
            return Result.Failure<OrganizationAccess>(OrganizationErrors.NotActive);
        }

        return Result.Success(access);
    }
}
