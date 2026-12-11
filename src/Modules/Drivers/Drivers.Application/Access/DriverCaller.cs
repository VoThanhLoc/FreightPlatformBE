using BuildingBlocks.Application.Results;
using Drivers.Application.Common;

namespace Drivers.Application.Access;

/// <summary>
/// The authenticated user and the organizations they may act for. Built from the validated access token and the
/// Organizations contract, never from request data: an organization id in a request only selects one of these grants.
/// </summary>
public sealed class DriverCaller(Guid userId, IReadOnlyList<OrganizationGrant> organizations)
{
    public Guid UserId { get; } = userId;

    public IReadOnlyList<OrganizationGrant> Organizations { get; } = organizations;

    public OrganizationGrant? GrantFor(Guid organizationId) => Organizations.FirstOrDefault(g => g.OrganizationId == organizationId);

    public IReadOnlyList<Guid> OrganizationsWith(string permission) =>
        Organizations.Where(g => g.Can(permission)).Select(g => g.OrganizationId).ToList();

    /// <summary>
    /// The caller's grant in <paramref name="organizationId"/> for a change: 404 when not a member (organization ids cannot
    /// be probed), 403 without the permission, 422 when the organization is not active.
    /// </summary>
    public Result<OrganizationGrant> RequireOrganizationChange(Guid organizationId, string permission)
    {
        var grant = GrantFor(organizationId);
        return grant is null ? Result.Failure<OrganizationGrant>(DriverErrors.OrganizationNotFound)
            : !grant.Can(permission) ? Result.Failure<OrganizationGrant>(DriverErrors.OrganizationForbidden)
            : !grant.IsActive ? Result.Failure<OrganizationGrant>(DriverErrors.OrganizationNotActive)
            : Result.Success(grant);
    }

    /// <summary>The caller's grant in <paramref name="organizationId"/> for a read: 404 when not a member, 403 without the permission.</summary>
    public Result<OrganizationGrant> RequireOrganizationRead(Guid organizationId, string permission)
    {
        var grant = GrantFor(organizationId);
        return grant is null ? Result.Failure<OrganizationGrant>(DriverErrors.OrganizationNotFound)
            : !grant.Can(permission) ? Result.Failure<OrganizationGrant>(DriverErrors.OrganizationForbidden)
            : Result.Success(grant);
    }
}
