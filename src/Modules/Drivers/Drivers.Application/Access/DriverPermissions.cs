namespace Drivers.Application.Access;

/// <summary>
/// Drivers permissions (<c>MODULE.RESOURCE.ACTION</c>), evaluated against one organization the caller is an active member
/// of, never globally. Read permissions are separate from management permissions. A driver always holds every read
/// permission on their own profile; the actions only a driver can take on their own profile (licences, documents,
/// resignation) are not permissions an organization can hold.
/// </summary>
public static class DriverPermissions
{
    public const string DriverRead = "DRIVERS.DRIVER.READ";
    public const string LicenseRead = "DRIVERS.LICENSE.READ";
    public const string DocumentRead = "DRIVERS.DOCUMENT.READ";
    public const string AffiliationRead = "DRIVERS.AFFILIATION.READ";
    public const string AffiliationManage = "DRIVERS.AFFILIATION.MANAGE";
    public const string AssignmentRead = "DRIVERS.ASSIGNMENT.READ";
    public const string AssignmentManage = "DRIVERS.ASSIGNMENT.MANAGE";

    public static readonly IReadOnlyList<string> All = [DriverRead, LicenseRead, DocumentRead, AffiliationRead, AffiliationManage, AssignmentRead, AssignmentManage];
}
