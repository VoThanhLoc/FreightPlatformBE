namespace Vehicles.Application.Access;

/// <summary>
/// Vehicles permissions (<c>MODULE.RESOURCE.ACTION</c>). They are evaluated against the party (the caller themself, or an
/// organization the caller is an active member of) that manages or operates the vehicle in question, never globally.
/// Read permissions are always separate from management permissions.
/// </summary>
public static class VehiclePermissions
{
    public const string VehicleRead = "VEHICLES.VEHICLE.READ";
    public const string VehicleManage = "VEHICLES.VEHICLE.MANAGE";
    public const string DocumentRead = "VEHICLES.DOCUMENT.READ";
    public const string OwnershipManage = "VEHICLES.OWNERSHIP.MANAGE";
    public const string AgreementRead = "VEHICLES.AGREEMENT.READ";
    public const string AgreementManage = "VEHICLES.AGREEMENT.MANAGE";

    public static readonly IReadOnlyList<string> All = [VehicleRead, VehicleManage, DocumentRead, OwnershipManage, AgreementRead, AgreementManage];
}
