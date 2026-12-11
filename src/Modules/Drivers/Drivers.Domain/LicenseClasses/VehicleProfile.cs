namespace Drivers.Domain.LicenseClasses;

/// <summary>
/// The facts about a vehicle that decide which licence class it needs, as published by the Vehicles module
/// (codes are the Vehicles codes). Weights in kg.
/// </summary>
public sealed record VehicleProfile(string VehicleTypeCode, decimal DesignGrossWeight, bool HasTrailer, string? TrailerTypeCode, decimal? TrailerGrossWeight)
{
    public const string TractorType = "TRACTOR";
    public const string TrailerType = "TRAILER";
    public const string SemiTrailer = "SEMI_TRAILER";

    /// <summary>A tractor unit: driven with a semi-trailer licence (for example CE).</summary>
    public bool IsTractor => VehicleTypeCode == TractorType;

    /// <summary>A trailer registered as a vehicle of its own: it is towed, never driven.</summary>
    public bool IsTrailerOnly => VehicleTypeCode == TrailerType;

    public bool HasSemiTrailer => HasTrailer && TrailerTypeCode == SemiTrailer;
}
