using BuildingBlocks.Domain;

namespace Vehicles.Domain.MasterData;

/// <summary>
/// Configurable master data: the kind of vehicle (TRUCK, TRACTOR, TRAILER, ...). Its rules are data, not code:
/// <see cref="RequiresBodyType"/>, <see cref="SupportsTrailer"/> and the compatible body types.
/// </summary>
public sealed class VehicleType : Entity<Guid>
{
    public const int CodeMaxLength = 40;
    public const int NameMaxLength = 100;

    private readonly List<VehicleTypeBodyType> _compatibleBodyTypes = [];

    private VehicleType(Guid id, string code, string name, bool isActive, bool requiresBodyType, bool supportsTrailer, int sortOrder)
        : base(id)
    {
        Code = code;
        Name = name;
        IsActive = isActive;
        RequiresBodyType = requiresBodyType;
        SupportsTrailer = supportsTrailer;
        SortOrder = sortOrder;
    }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>A vehicle of this type must have a body type (false for a tractor unit, which carries no cargo body).</summary>
    public bool RequiresBodyType { get; private set; }

    /// <summary>A vehicle of this type may be registered with a trailer.</summary>
    public bool SupportsTrailer { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>Body types that may be fitted to this vehicle type. None means the type takes no body type at all.</summary>
    public IReadOnlyCollection<VehicleTypeBodyType> CompatibleBodyTypes => _compatibleBodyTypes.AsReadOnly();

    public bool IsCompatibleWith(Guid bodyTypeId) => _compatibleBodyTypes.Any(c => c.VehicleBodyTypeId == bodyTypeId);

    /// <summary>Creates a vehicle type (for tests and future master-data management; seeded rows come from the migration).</summary>
    public static VehicleType Create(Guid id, string code, string name, bool requiresBodyType, bool supportsTrailer, IEnumerable<Guid> compatibleBodyTypeIds, bool isActive = true, int sortOrder = 0)
    {
        ArgumentNullException.ThrowIfNull(compatibleBodyTypeIds);
        var type = new VehicleType(id, MasterDataCode.Require(code), name, isActive, requiresBodyType, supportsTrailer, sortOrder);
        type._compatibleBodyTypes.AddRange(compatibleBodyTypeIds.Distinct().Select(bodyTypeId => new VehicleTypeBodyType(id, bodyTypeId)));
        if (requiresBodyType && type._compatibleBodyTypes.Count == 0)
        {
            throw new DomainException("VehicleType.NoCompatibleBodyType", "A vehicle type that requires a body type needs at least one compatible body type.");
        }

        return type;
    }
}
