using BuildingBlocks.Domain;

namespace Vehicles.Domain.MasterData;

/// <summary>
/// Configurable master data: the cargo body of a vehicle (CONTAINER, FLATBED, BOX, ...). Stored in the database, not as an
/// enum, so new body types can be added without a code change. Inactive body types cannot be chosen for new or updated
/// vehicles but remain valid on existing ones.
/// </summary>
public sealed class VehicleBodyType : Entity<Guid>
{
    public const int CodeMaxLength = 40;
    public const int NameMaxLength = 100;

    private VehicleBodyType(Guid id, string code, string name, bool isActive, int sortOrder)
        : base(id)
    {
        Code = code;
        Name = name;
        IsActive = isActive;
        SortOrder = sortOrder;
    }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public bool IsActive { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>Creates a body type (for tests and future master-data management; seeded rows come from the migration).</summary>
    public static VehicleBodyType Create(Guid id, string code, string name, bool isActive = true, int sortOrder = 0) =>
        new(id, MasterDataCode.Require(code), name, isActive, sortOrder);
}
