using Organizations.Contracts;
using static Drivers.Application.Access.DriverPermissions;

namespace Drivers.Application.Access;

/// <summary>
/// What organization-scoped roles allow in the Drivers module (owned by this module; Organizations only says which roles a
/// member holds). OWNER and ADMIN manage affiliations; MANAGER and DISPATCHER assign drivers to vehicles; ACCOUNTANT
/// reads; DRIVER and MEMBER have no access to other drivers. Organizations only ever see drivers with an open affiliation
/// with them, and see licence numbers masked.
/// </summary>
public static class DriverRolePolicy
{
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> Matrix = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
    {
        [OrganizationRoleCodes.Owner] = Set([.. All]),
        [OrganizationRoleCodes.Admin] = Set([.. All]),
        [OrganizationRoleCodes.Manager] = Set(DriverRead, LicenseRead, DocumentRead, AffiliationRead, AssignmentRead, AssignmentManage),
        [OrganizationRoleCodes.Dispatcher] = Set(DriverRead, LicenseRead, AffiliationRead, AssignmentRead, AssignmentManage),
        [OrganizationRoleCodes.Accountant] = Set(DriverRead, AffiliationRead, AssignmentRead),
        [OrganizationRoleCodes.Driver] = Set(),
        [OrganizationRoleCodes.Member] = Set(),
    };

    public static IReadOnlySet<string> PermissionsOf(IEnumerable<string> roleCodes) =>
        roleCodes.SelectMany(role => Matrix.TryGetValue(role, out var permissions) ? permissions : Enumerable.Empty<string>())
            .ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> Set(params string[] permissions) => new(permissions, StringComparer.Ordinal);
}
