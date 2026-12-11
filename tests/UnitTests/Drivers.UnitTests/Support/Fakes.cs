using BuildingBlocks.Application.Abstractions;
using Identity.Contracts;
using Organizations.Contracts;
using Vehicles.Contracts;

namespace Drivers.UnitTests.Support;

internal sealed class FakeClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = DriverBuilder.Now;
}

internal sealed class FakeCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }

    public bool IsAuthenticated => UserId is not null;
}

internal sealed class FakeUserDirectory : IUserDirectory
{
    public Dictionary<Guid, UserIdentity> Users { get; } = [];

    public Task<UserIdentity?> GetUserAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Users.GetValueOrDefault(userId));

    public Task<IReadOnlyDictionary<Guid, string>> GetFullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(userIds.Where(Users.ContainsKey).ToDictionary(id => id, id => Users[id].FullName));
}

/// <summary>Organizations and active memberships as the Organizations contract would report them.</summary>
internal sealed class FakeOrganizationDirectory : IOrganizationDirectory
{
    public Dictionary<Guid, OrganizationInfo> Organizations { get; } = [];

    /// <summary>(organization, user) → role codes of an active membership.</summary>
    public Dictionary<(Guid OrganizationId, Guid UserId), string[]> Memberships { get; } = [];

    public Task<OrganizationInfo?> GetOrganizationAsync(Guid organizationId, CancellationToken cancellationToken) =>
        Task.FromResult(Organizations.GetValueOrDefault(organizationId));

    public Task<IReadOnlyList<OrganizationMembershipInfo>> ListActiveMembershipsAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OrganizationMembershipInfo>>(Memberships
            .Where(m => m.Key.UserId == userId)
            .Select(m => new OrganizationMembershipInfo(m.Key.OrganizationId, Organizations[m.Key.OrganizationId].OrganizationType, Organizations[m.Key.OrganizationId].Status, m.Value))
            .ToList());
}

/// <summary>Vehicles as the Vehicles contract would report them.</summary>
internal sealed class FakeVehicleDirectory : IVehicleDirectory
{
    public Dictionary<Guid, VehicleFacts> Vehicles { get; } = [];

    public Task<VehicleFacts?> GetVehicleFactsAsync(Guid vehicleId, CancellationToken cancellationToken) => Task.FromResult(Vehicles.GetValueOrDefault(vehicleId));
}
