using BuildingBlocks.Domain;

namespace Drivers.Domain.LicenseClasses;

/// <summary>
/// A driving licence class and what it allows a driver to drive, as configurable master data (schema <c>drivers</c>).
/// Compatibility is described by capabilities rather than by a hardcoded table of which class includes which:
/// <list type="bullet">
/// <item><see cref="MaxVehicleGrossWeight"/>: the heaviest design gross weight (kg) of the towing vehicle; null = no limit.</item>
/// <item><see cref="MaxTrailerGrossWeight"/>: the heaviest towed (full) trailer (kg); null = no limit.</item>
/// <item><see cref="AllowsSemiTrailer"/>: tractor units and semi-trailer combinations.</item>
/// </list>
/// The seeded values (Vietnamese classes under the 2024 Road Traffic Order and Safety Law plus still-valid older
/// classes) are the platform's reading of the law and must be confirmed by the business; they can be changed in data
/// without a code change.
/// </summary>
public sealed class LicenseClass : Entity<Guid>
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 200;

    private LicenseClass(Guid id, string code, string name, LicenseRegime regime, decimal? maxVehicleGrossWeight, decimal? maxTrailerGrossWeight, bool allowsSemiTrailer, bool hasExpiry, bool isActive, int sortOrder)
        : base(id)
    {
        Code = code;
        Name = name;
        Regime = regime;
        MaxVehicleGrossWeight = maxVehicleGrossWeight;
        MaxTrailerGrossWeight = maxTrailerGrossWeight;
        AllowsSemiTrailer = allowsSemiTrailer;
        HasExpiry = hasExpiry;
        IsActive = isActive;
        SortOrder = sortOrder;
    }

    /// <summary>Stable code, for example <c>C</c> or <c>LEGACY_FC</c> (older classes are prefixed: their letters were reused).</summary>
    public string Code { get; private set; }

    public string Name { get; private set; }

    public LicenseRegime Regime { get; private set; }

    public decimal? MaxVehicleGrossWeight { get; private set; }

    public decimal? MaxTrailerGrossWeight { get; private set; }

    public bool AllowsSemiTrailer { get; private set; }

    /// <summary>Whether licences of this class carry an expiry date (all goods-vehicle classes do).</summary>
    public bool HasExpiry { get; private set; }

    /// <summary>Inactive classes cannot be used for new licence records; existing records stay valid until they expire.</summary>
    public bool IsActive { get; private set; }

    public int SortOrder { get; private set; }

    public static LicenseClass Create(Guid id, string code, string name, LicenseRegime regime, decimal? maxVehicleGrossWeight, decimal? maxTrailerGrossWeight, bool allowsSemiTrailer, bool hasExpiry = true, bool isActive = true, int sortOrder = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (maxVehicleGrossWeight is <= 0 || maxTrailerGrossWeight is < 0)
        {
            throw new DomainException("LicenseClass.LimitsInvalid", "Licence class weight limits must be positive.");
        }

        return new LicenseClass(id, code, name, regime, maxVehicleGrossWeight, maxTrailerGrossWeight, allowsSemiTrailer, hasExpiry, isActive, sortOrder);
    }

    /// <summary>Whether this class allows driving <paramref name="vehicle"/>, and if not, why.</summary>
    public LicenseCoverage Covers(VehicleProfile vehicle)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        if (MaxVehicleGrossWeight is { } maxGross && vehicle.DesignGrossWeight > maxGross)
        {
            return LicenseCoverage.WeightNotCovered;
        }

        if (vehicle.IsTractor || vehicle.HasSemiTrailer)
        {
            return AllowsSemiTrailer ? LicenseCoverage.Covered : LicenseCoverage.TrailerNotCovered;
        }

        if (!vehicle.HasTrailer || MaxTrailerGrossWeight is not { } maxTrailer)
        {
            return LicenseCoverage.Covered;
        }

        return vehicle.TrailerGrossWeight is not { } trailerWeight ? LicenseCoverage.TrailerWeightUnknown
            : trailerWeight <= maxTrailer ? LicenseCoverage.Covered
            : LicenseCoverage.TrailerNotCovered;
    }
}
