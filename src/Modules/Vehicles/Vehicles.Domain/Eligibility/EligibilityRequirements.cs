using Vehicles.Domain.Common;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Domain.Eligibility;

/// <summary>
/// What a job asks of a vehicle. Empty sets and null values mean "no requirement". Weights in kg, volume in m³.
/// </summary>
public sealed record EligibilityRequirements
{
    public static readonly EligibilityRequirements None = new();

    /// <summary>Accepted vehicle type codes; empty accepts any type.</summary>
    public IReadOnlySet<string> VehicleTypeCodes { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Accepted body type codes; empty accepts any (or no) body type.</summary>
    public IReadOnlySet<string> BodyTypeCodes { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    public decimal? MinPayloadCapacity { get; init; }

    /// <summary>Upper limit for the gross combination weight (design gross weight plus trailer gross weight).</summary>
    public decimal? MaxGrossWeight { get; init; }

    public decimal? MinVolume { get; init; }

    public bool RequiresTrailer { get; init; }

    /// <summary>Accepted trailer types for a vehicle with a trailer; empty accepts any.</summary>
    public IReadOnlySet<TrailerType> TrailerTypes { get; init; } = new HashSet<TrailerType>();

    public SpecialVehicleType? RequiredSpecialVehicleType { get; init; }

    /// <summary>The party that would operate the vehicle: it must hold an agreement in effect. Null accepts any operator.</summary>
    public PartyReference? Operator { get; init; }
}
