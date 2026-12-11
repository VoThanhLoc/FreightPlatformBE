namespace Vehicles.Contracts;

/// <summary>A vehicle's driving-relevant facts and the parties entitled to act for it today.</summary>
/// <param name="VehicleTypeCode">Vehicle type code, for example <c>TRUCK</c> or <c>TRACTOR</c>.</param>
/// <param name="Status"><c>ACTIVE</c>, <c>INACTIVE</c> or <c>DECOMMISSIONED</c>.</param>
/// <param name="DesignGrossWeight">Design gross vehicle weight in kg.</param>
/// <param name="TrailerType"><c>SEMI_TRAILER</c>, <c>FULL_TRAILER</c> or <c>OTHER</c>; null without trailer.</param>
/// <param name="TrailerGrossWeight">Trailer gross weight in kg, when known.</param>
/// <param name="SpecialVehicleType">For example <c>HAZARDOUS_GOODS</c>; null when not special.</param>
/// <param name="VerifiedOwner">The verified owner, or null while ownership is unverified.</param>
/// <param name="AuthorizedOperators">Operators of agreements in effect today that the verified owner granted.</param>
public sealed record VehicleFacts(
    Guid VehicleId,
    string VehicleTypeCode,
    string Status,
    decimal DesignGrossWeight,
    bool HasTrailer,
    string? TrailerType,
    decimal? TrailerGrossWeight,
    string? SpecialVehicleType,
    VehicleParty? VerifiedOwner,
    IReadOnlyList<VehicleParty> AuthorizedOperators)
{
    public bool IsActive => Status == "ACTIVE";
}
