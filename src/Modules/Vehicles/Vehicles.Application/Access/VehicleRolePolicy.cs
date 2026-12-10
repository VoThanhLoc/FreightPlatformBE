using Organizations.Contracts;
using static Vehicles.Application.Access.VehiclePermissions;

namespace Vehicles.Application.Access;

/// <summary>
/// What organization-scoped roles allow in the Vehicles module (owned by this module; the Organizations module only says
/// which roles a member holds). Legal ownership and operating agreements are managed by OWNER and ADMIN only; MANAGER
/// manages the fleet records; DISPATCHER and ACCOUNTANT read; DRIVER and MEMBER have no vehicle access yet (driver
/// assignment is a later module). An individual acting for themself holds every permission on their own vehicles.
/// </summary>
public static class VehicleRolePolicy
{
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> Matrix = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
    {
        [OrganizationRoleCodes.Owner] = Set(VehicleRead, VehicleManage, DocumentRead, OwnershipManage, AgreementRead, AgreementManage),
        [OrganizationRoleCodes.Admin] = Set(VehicleRead, VehicleManage, DocumentRead, OwnershipManage, AgreementRead, AgreementManage),
        [OrganizationRoleCodes.Manager] = Set(VehicleRead, VehicleManage, DocumentRead, AgreementRead),
        [OrganizationRoleCodes.Dispatcher] = Set(VehicleRead, AgreementRead),
        [OrganizationRoleCodes.Accountant] = Set(VehicleRead, AgreementRead),
        [OrganizationRoleCodes.Driver] = Set(),
        [OrganizationRoleCodes.Member] = Set(),
    };

    public static readonly IReadOnlySet<string> Individual = Set([.. All]);

    public static IReadOnlySet<string> PermissionsOf(IEnumerable<string> roleCodes) =>
        roleCodes.SelectMany(role => Matrix.TryGetValue(role, out var permissions) ? permissions : Enumerable.Empty<string>())
            .ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> Set(params string[] permissions) => new(permissions, StringComparer.Ordinal);
}
