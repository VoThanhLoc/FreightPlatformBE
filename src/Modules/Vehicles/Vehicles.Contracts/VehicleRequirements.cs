namespace Vehicles.Contracts;

/// <summary>
/// What a job requires of a vehicle. Null or empty means "no requirement". Codes are the Vehicles codes
/// (vehicle types such as <c>TRUCK</c>, body types such as <c>BOX</c>, trailer types such as <c>SEMI_TRAILER</c>,
/// special vehicle types such as <c>HAZARDOUS_GOODS</c>). Weights in kg, volume in m³.
/// </summary>
/// <param name="OperatorType"><c>USER</c> or <c>ORGANIZATION</c>: the party that would operate the vehicle; it must hold an agreement in effect.</param>
public sealed record VehicleRequirements(
    IReadOnlyList<string>? VehicleTypeCodes = null,
    IReadOnlyList<string>? BodyTypeCodes = null,
    decimal? MinPayloadCapacity = null,
    decimal? MaxGrossWeight = null,
    decimal? MinVolume = null,
    bool RequiresTrailer = false,
    IReadOnlyList<string>? TrailerTypes = null,
    string? RequiredSpecialVehicleType = null,
    string? OperatorType = null,
    Guid? OperatorId = null);
