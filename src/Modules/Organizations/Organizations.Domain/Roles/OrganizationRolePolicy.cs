using static Organizations.Domain.Roles.OrganizationPermissions;
using static Organizations.Domain.Roles.OrganizationRoleCodes;

namespace Organizations.Domain.Roles;

/// <summary>
/// The organization authorization matrix and the privilege-escalation rules. Pure functions over role codes, so every rule
/// is unit tested and the documented matrix (docs/business/organizations.md) is generated from the same data.
/// <list type="bullet">
/// <item><b>Permissions</b>: a member holds the union of the permissions of their roles (<see cref="Matrix"/>).</item>
/// <item><b>Rank</b>: OWNER 100 &gt; ADMIN 80 &gt; MANAGER 60 &gt; DISPATCHER = ACCOUNTANT 40 &gt; DRIVER = MEMBER 20.
/// A member's rank is the highest rank of their roles.</item>
/// <item><b>Granting</b>: a role can be granted (assigned, removed or put on an invitation) only by a member whose rank
/// is strictly higher than the role's rank. OWNER is never granted: it moves only by an explicit ownership transfer.</item>
/// <item><b>Managing a member</b> (suspend, reactivate, remove, change roles): only a member with strictly higher rank
/// than the target, and never oneself.</item>
/// </list>
/// </summary>
public static class OrganizationRolePolicy
{
    public static readonly IReadOnlyDictionary<string, int> Ranks = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [Owner] = 100,
        [Admin] = 80,
        [Manager] = 60,
        [Dispatcher] = 40,
        [Accountant] = 40,
        [Driver] = 20,
        [Member] = 20,
    };

    /// <summary>Permissions granted by each role.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> Matrix = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
    {
        [Owner] = Set(
            OrganizationRead, OrganizationUpdate, MemberRead, MemberManage, RoleAssign, OwnershipTransfer,
            InvitationRead, InvitationManage, DocumentRead, DocumentManage, AddressRead, AddressManage),
        [Admin] = Set(
            OrganizationRead, OrganizationUpdate, MemberRead, MemberManage, RoleAssign,
            InvitationRead, InvitationManage, DocumentRead, DocumentManage, AddressRead, AddressManage),
        [Manager] = Set(OrganizationRead, MemberRead, InvitationRead, InvitationManage, DocumentRead, AddressRead, AddressManage),
        [Dispatcher] = Set(OrganizationRead, MemberRead, AddressRead),
        [Accountant] = Set(OrganizationRead, DocumentRead, AddressRead),
        [Driver] = Set(OrganizationRead, AddressRead),
        [Member] = Set(OrganizationRead, AddressRead),
    };

    public static bool HasPermission(IEnumerable<string> roleCodes, string permission) =>
        roleCodes.Any(role => Matrix.TryGetValue(role, out var permissions) && permissions.Contains(permission));

    public static IReadOnlyList<string> PermissionsOf(IEnumerable<string> roleCodes) =>
        roleCodes.SelectMany(role => Matrix.TryGetValue(role, out var permissions) ? permissions : Enumerable.Empty<string>())
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>Highest rank among the roles; 0 when there are none (or none is known).</summary>
    public static int RankOf(IEnumerable<string> roleCodes) =>
        roleCodes.Select(role => Ranks.GetValueOrDefault(role)).DefaultIfEmpty(0).Max();

    /// <summary>Whether an actor with <paramref name="actorRoleCodes"/> may grant or revoke <paramref name="roleCode"/>.</summary>
    public static bool CanGrant(IEnumerable<string> actorRoleCodes, string roleCode) =>
        !string.Equals(roleCode, Owner, StringComparison.Ordinal)
        && Ranks.TryGetValue(roleCode, out var roleRank)
        && RankOf(actorRoleCodes) > roleRank;

    /// <summary>Whether an actor may manage a member whose roles are <paramref name="targetRoleCodes"/>.</summary>
    public static bool CanManage(IEnumerable<string> actorRoleCodes, IEnumerable<string> targetRoleCodes) =>
        RankOf(actorRoleCodes) > RankOf(targetRoleCodes);

    private static HashSet<string> Set(params string[] permissions) => new(permissions, StringComparer.Ordinal);
}
