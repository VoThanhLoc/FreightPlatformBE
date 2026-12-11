using BuildingBlocks.Application.Abstractions;
using Organizations.Contracts;

namespace Drivers.Application.Access;

/// <summary>Resolves the <see cref="DriverCaller"/> once per request (scoped).</summary>
public sealed class DriverCallerResolver(ICurrentUser currentUser, IOrganizationDirectory organizations)
{
    private DriverCaller? _caller;

    public Guid CurrentUserId => currentUser.UserId
        ?? throw new InvalidOperationException("Driver use cases require an authenticated user.");

    public async Task<DriverCaller> ResolveAsync(CancellationToken cancellationToken)
    {
        if (_caller is not null && _caller.UserId == CurrentUserId)
        {
            return _caller;
        }

        var userId = CurrentUserId;
        var grants = (await organizations.ListActiveMembershipsAsync(userId, cancellationToken))
            .Select(m => new OrganizationGrant(m.OrganizationId, DriverRolePolicy.PermissionsOf(m.RoleCodes), m.IsOrganizationActive))
            .ToList();
        _caller = new DriverCaller(userId, grants);
        return _caller;
    }
}
