using BuildingBlocks.Application.Abstractions;
using Organizations.Contracts;
using Vehicles.Domain.Common;

namespace Vehicles.Application.Access;

/// <summary>Resolves the <see cref="VehicleCaller"/> once per request (scoped).</summary>
public sealed class VehicleCallerResolver(ICurrentUser currentUser, IOrganizationDirectory organizations)
{
    private VehicleCaller? _caller;

    public Guid CurrentUserId => currentUser.UserId
        ?? throw new InvalidOperationException("Vehicle use cases require an authenticated user.");

    public async Task<VehicleCaller> ResolveAsync(CancellationToken cancellationToken)
    {
        if (_caller is not null && _caller.UserId == CurrentUserId)
        {
            return _caller;
        }

        var userId = CurrentUserId;
        var grants = new List<PartyGrant> { new(PartyReference.User(userId), VehicleRolePolicy.Individual, IsActive: true) };
        foreach (var membership in await organizations.ListActiveMembershipsAsync(userId, cancellationToken))
        {
            grants.Add(new PartyGrant(PartyReference.Organization(membership.OrganizationId), VehicleRolePolicy.PermissionsOf(membership.RoleCodes), membership.IsOrganizationActive));
        }

        _caller = new VehicleCaller(userId, grants);
        return _caller;
    }
}
