using System.Diagnostics.CodeAnalysis;
using Vehicles.Domain.Common;

namespace Vehicles.Domain.Vehicles;

/// <summary>
/// The validated technical description of a vehicle. Units: kilograms for weights, metres for dimensions, cubic metres for
/// volume; all <see cref="decimal"/> (never floating point) with at most 2 decimals. The bounds are sanity limits that
/// reject typing mistakes, not legal limits: what a vehicle may carry on a given road is a matter for the eligibility check.
/// </summary>
public sealed record VehicleSpecification
{
    public const int TextMaxLength = 100;
    public const int ColorMaxLength = 50;
    public const int MinManufactureYear = 1950;
    public const decimal MaxWeightKg = 500_000m;
    public const decimal MaxLengthM = 50m;
    public const decimal MaxWidthM = 10m;
    public const decimal MaxHeightM = 10m;
    public const int Decimals = 2;

    private VehicleSpecification()
    {
    }

    public string? Manufacturer { get; private init; }

    public string? Model { get; private init; }

    public int? ManufactureYear { get; private init; }

    public string? Color { get; private init; }

    /// <summary>Design (manufacturer's) gross vehicle weight, kg.</summary>
    public decimal DesignGrossWeight { get; private init; }

    /// <summary>Permitted payload, kg. Never more than the design gross weight.</summary>
    public decimal PayloadCapacity { get; private init; }

    public decimal Length { get; private init; }

    public decimal Width { get; private init; }

    public decimal Height { get; private init; }

    /// <summary>Cargo volume, m³; optional, and never more than the outer length × width × height.</summary>
    public decimal? Volume { get; private init; }

    public bool HasTrailer { get; private init; }

    public TrailerType? TrailerType { get; private init; }

    /// <summary>Gross weight of the trailer, kg; required exactly when <see cref="HasTrailer"/>.</summary>
    public decimal? TrailerGrossWeight { get; private init; }

    public TransmissionType? TransmissionType { get; private init; }

    public SpecialVehicleType? SpecialVehicleType { get; private init; }

    /// <param name="currentYear">The current UTC year: a vehicle can be at most one model year ahead.</param>
    public static bool TryCreate(
        string? manufacturer,
        string? model,
        int? manufactureYear,
        string? color,
        decimal designGrossWeight,
        decimal payloadCapacity,
        decimal length,
        decimal width,
        decimal height,
        decimal? volume,
        bool hasTrailer,
        TrailerType? trailerType,
        decimal? trailerGrossWeight,
        TransmissionType? transmissionType,
        SpecialVehicleType? specialVehicleType,
        int currentYear,
        [NotNullWhen(true)] out VehicleSpecification? specification,
        [NotNullWhen(false)] out ValidationFailure? failure)
    {
        specification = null;
        failure = Validate(manufacturer, model, color, manufactureYear, designGrossWeight, payloadCapacity, length, width, height, volume, hasTrailer, trailerType, trailerGrossWeight, transmissionType, specialVehicleType, currentYear);
        if (failure is not null)
        {
            return false;
        }

        specification = new VehicleSpecification
        {
            Manufacturer = Text.CollapseWhitespace(manufacturer),
            Model = Text.CollapseWhitespace(model),
            ManufactureYear = manufactureYear,
            Color = Text.CollapseWhitespace(color),
            DesignGrossWeight = designGrossWeight,
            PayloadCapacity = payloadCapacity,
            Length = length,
            Width = width,
            Height = height,
            Volume = volume,
            HasTrailer = hasTrailer,
            TrailerType = trailerType,
            TrailerGrossWeight = trailerGrossWeight,
            TransmissionType = transmissionType,
            SpecialVehicleType = specialVehicleType,
        };
        return true;
    }

    private static ValidationFailure? Validate(
        string? manufacturer, string? model, string? color, int? manufactureYear,
        decimal grossWeight, decimal payload, decimal length, decimal width, decimal height, decimal? volume,
        bool hasTrailer, TrailerType? trailerType, decimal? trailerGrossWeight,
        TransmissionType? transmissionType, SpecialVehicleType? specialVehicleType, int currentYear)
    {
        if (!Text.TryOptional(manufacturer, TextMaxLength, out _) || !Text.TryOptional(model, TextMaxLength, out _) || !Text.TryOptional(color, ColorMaxLength, out _))
        {
            return new("Vehicle.DescriptionInvalid", $"Manufacturer and model can have at most {TextMaxLength} characters, colour at most {ColorMaxLength}.");
        }

        if (manufactureYear is { } year && (year < MinManufactureYear || year > currentYear + 1))
        {
            return new("Vehicle.ManufactureYearInvalid", $"The manufacture year must be between {MinManufactureYear} and {currentYear + 1}.");
        }

        if (!InRange(grossWeight, MaxWeightKg) || !HasScale(grossWeight))
        {
            return new("Vehicle.DesignGrossWeightInvalid", $"The design gross weight must be greater than 0 and at most {MaxWeightKg} kg, with at most {Decimals} decimals.");
        }

        if (payload < 0 || payload > grossWeight || !HasScale(payload))
        {
            return new("Vehicle.PayloadCapacityInvalid", "The payload capacity must be between 0 and the design gross weight, with at most 2 decimals.");
        }

        if (!InRange(length, MaxLengthM) || !InRange(width, MaxWidthM) || !InRange(height, MaxHeightM) || !HasScale(length) || !HasScale(width) || !HasScale(height))
        {
            return new("Vehicle.DimensionsInvalid", $"Length (at most {MaxLengthM} m), width (at most {MaxWidthM} m) and height (at most {MaxHeightM} m) must be greater than 0, with at most 2 decimals.");
        }

        if (volume is { } cargoVolume && (cargoVolume <= 0 || cargoVolume > length * width * height || !HasScale(cargoVolume)))
        {
            return new("Vehicle.VolumeInvalid", "The cargo volume must be greater than 0 and at most length × width × height, with at most 2 decimals.");
        }

        if (hasTrailer)
        {
            if (trailerType is not { } type || !Enum.IsDefined(type) || trailerGrossWeight is not { } trailerWeight || !InRange(trailerWeight, MaxWeightKg) || !HasScale(trailerWeight))
            {
                return new("Vehicle.TrailerInvalid", "A vehicle with a trailer needs a trailer type and a trailer gross weight greater than 0.");
            }
        }
        else if (trailerType is not null || trailerGrossWeight is not null)
        {
            return new("Vehicle.TrailerInvalid", "Trailer type and trailer gross weight can only be given for a vehicle with a trailer.");
        }

        if ((transmissionType is { } transmission && !Enum.IsDefined(transmission)) || (specialVehicleType is { } special && !Enum.IsDefined(special)))
        {
            return new("Vehicle.SpecificationInvalid", "The transmission or special vehicle type is not valid.");
        }

        return null;
    }

    private static bool InRange(decimal value, decimal max) => value > 0 && value <= max;

    private static bool HasScale(decimal value) => decimal.Round(value, Decimals) == value;
}
