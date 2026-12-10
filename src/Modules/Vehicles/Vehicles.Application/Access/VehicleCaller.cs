using Vehicles.Domain.Common;

namespace Vehicles.Application.Access;

/// <summary>
/// The authenticated user and every party they may act for: themself, and each organization they are an active member of.
/// Built from the validated access token and the Organizations contract, never from request data.
/// </summary>
public sealed class VehicleCaller(Guid userId, IReadOnlyList<PartyGrant> grants)
{
    public Guid UserId { get; } = userId;

    public IReadOnlyList<PartyGrant> Grants { get; } = grants;

    public PartyReference Self => PartyReference.User(UserId);

    public PartyGrant? GrantFor(PartyReference? party) => party is null ? null : Grants.FirstOrDefault(g => g.Party == party);

    public IReadOnlyList<PartyReference> PartiesWith(string permission) =>
        Grants.Where(g => g.Can(permission)).Select(g => g.Party).ToList();

    /// <summary>Whether the user is <paramref name="party"/> or an active member of it (used to refuse self-verification).</summary>
    public bool IsOrBelongsTo(PartyReference party) => GrantFor(party) is not null;
}
