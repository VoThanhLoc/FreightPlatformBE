using BuildingBlocks.Application.Results;
using Drivers.Application.Common;
using Drivers.Domain.Drivers;

namespace Drivers.Application.Access;

/// <summary>
/// The caller's relation to one driver, evaluated on the loaded aggregate (so changing an id in the URL never reaches
/// another driver):
/// <list type="bullet">
/// <item><b>Self</b>: the caller is the driver. Reads everything of their own and takes the driver-only actions.</item>
/// <item><b>Organization</b>: the caller is an active member of an organization the driver has an open (not terminated)
/// affiliation with. Permissions come from the caller's roles there (<see cref="DriverRolePolicy"/>).</item>
/// </list>
/// No relation: 404 (driver ids cannot be probed). A relation without the permission: 403. <c>PLATFORM_ADMIN</c> gives no
/// relation: platform operators only use the verification endpoints.
/// </summary>
public sealed class DriverAccess
{
    private DriverAccess(bool isSelf, IReadOnlyList<OrganizationGrant> organizations)
    {
        IsSelf = isSelf;
        Organizations = organizations;
    }

    public bool IsSelf { get; }

    /// <summary>The caller's grants in organizations the driver is affiliated with (open affiliations).</summary>
    public IReadOnlyList<OrganizationGrant> Organizations { get; }

    public bool IsRelated => IsSelf || Organizations.Count > 0;

    public static DriverAccess Evaluate(Driver driver, DriverCaller caller)
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(caller);
        var organizations = caller.Organizations.Where(g => driver.OpenAffiliationWith(g.OrganizationId) is not null).ToList();
        return new DriverAccess(driver.UserId == caller.UserId, organizations);
    }

    public bool CanRead(string permission) => IsSelf || Organizations.Any(g => g.Can(permission));

    /// <summary>Read access: 404 without relation, 403 without the permission.</summary>
    public Error? RequireRead(string permission) =>
        !IsRelated ? DriverErrors.NotFound
        : !CanRead(permission) ? DriverErrors.Forbidden
        : null;

    /// <summary>A driver-only action: 404 without relation, 403 for an organization.</summary>
    public Error? RequireSelf() =>
        IsSelf ? null
        : IsRelated ? DriverErrors.SelfOnly
        : DriverErrors.NotFound;
}
