namespace Vehicles.Application.Common;

/// <summary>A vehicle's classification and technical data as received from a client (codes still unparsed).</summary>
public sealed record VehicleSpecificationInput(
    string? VehicleType,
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
    string? SpecialVehicleType);
