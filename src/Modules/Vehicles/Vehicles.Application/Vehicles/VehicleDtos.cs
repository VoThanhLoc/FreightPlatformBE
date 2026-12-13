using Vehicles.Application.Access;
using Vehicles.Domain.Common;
using Vehicles.Domain.MasterData;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Vehicles;

public sealed record RegisterVehicleCommand(string? LicensePlate, Common.VehicleSpecificationInput Specification, string? OwnerType, Guid? OwnerOrganizationId, DateOnly OwnershipStartDate);

public sealed record UpdateVehicleCommand(Guid VehicleId, Common.VehicleSpecificationInput Specification);

/// <param name="Relation"><c>MANAGER</c> (the caller acts for the verified owner or the registering party) or <c>OPERATOR</c>.</param>
public sealed record VehicleSummaryDto(Guid Id, string VehicleCode, string LicensePlate, string VehicleType, string? BodyType, string Status, string Relation, DateTimeOffset UpdatedAt);

/// <param name="OwnershipStatus"><c>VERIFIED</c>, <c>PENDING_VERIFICATION</c> or <c>NOT_VERIFIED</c>.</param>
/// <param name="Relation"><c>MANAGER</c> (the managing party grants the caller VEHICLES.VEHICLE.READ) or <c>OPERATOR</c>.</param>
/// <param name="Permissions">
/// The current caller's effective vehicle-wide permissions on this vehicle (<see cref="VehicleAccess.EffectivePermissions"/>),
/// computed for every response. Informational for clients: the API authorizes every request on its own.
/// </param>
public sealed record VehicleDto(
    Guid Id,
    string VehicleCode,
    string LicensePlate,
    string VehicleType,
    string? BodyType,
    string? Manufacturer,
    string? Model,
    int? ManufactureYear,
    string? Color,
    decimal DesignGrossWeight,
    decimal PayloadCapacity,
    decimal Length,
    decimal Width,
    decimal Height,
    decimal? Volume,
    bool HasTrailer,
    string? TrailerType,
    decimal? TrailerGrossWeight,
    string? TransmissionType,
    string? SpecialVehicleType,
    string Status,
    string OwnershipStatus,
    string Relation,
    IReadOnlyList<string> Permissions,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    /// <summary>The vehicle as seen by the caller whose <paramref name="access"/> was evaluated on this same aggregate.</summary>
    public static VehicleDto From(Vehicle vehicle, VehicleAccess access, IReadOnlyList<VehicleType> types, IReadOnlyList<VehicleBodyType> bodies)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        ArgumentNullException.ThrowIfNull(access);
        var ownership = vehicle.VerifiedOwnership is not null ? "VERIFIED" : vehicle.PendingOwnershipClaim is not null ? "PENDING_VERIFICATION" : "NOT_VERIFIED";
        return new VehicleDto(
            vehicle.Id, vehicle.VehicleCode, vehicle.LicensePlate, TypeCode(types, vehicle.VehicleTypeId), BodyCode(bodies, vehicle.VehicleBodyTypeId),
            vehicle.Manufacturer, vehicle.Model, vehicle.ManufactureYear, vehicle.Color, vehicle.DesignGrossWeight, vehicle.PayloadCapacity,
            vehicle.Length, vehicle.Width, vehicle.Height, vehicle.Volume, vehicle.HasTrailer, Code(vehicle.TrailerType), vehicle.TrailerGrossWeight,
            Code(vehicle.TransmissionType), Code(vehicle.SpecialVehicleType), EnumCode.ToCode(vehicle.Status), ownership,
            RelationCode(access.ManagerCan(VehiclePermissions.VehicleRead)), access.EffectivePermissions(), vehicle.CreatedAt, vehicle.UpdatedAt);
    }

    internal static string RelationCode(bool managed) => managed ? "MANAGER" : "OPERATOR";

    internal static string TypeCode(IReadOnlyList<VehicleType> types, Guid id) => types.Single(t => t.Id == id).Code;

    internal static string? BodyCode(IReadOnlyList<VehicleBodyType> bodies, Guid? id) => id is { } bodyId ? bodies.Single(b => b.Id == bodyId).Code : null;

    private static string? Code<TEnum>(TEnum? value)
        where TEnum : struct, Enum => value is { } v ? EnumCode.ToCode(v) : null;
}

public sealed record VehicleTypeDto(string Code, string Name, bool IsActive, bool RequiresBodyType, bool SupportsTrailer, IReadOnlyList<string> CompatibleBodyTypes);

public sealed record VehicleBodyTypeDto(string Code, string Name, bool IsActive);

public sealed record VehicleMasterDataDto(IReadOnlyList<VehicleTypeDto> VehicleTypes, IReadOnlyList<VehicleBodyTypeDto> BodyTypes);
