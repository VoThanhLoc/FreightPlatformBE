namespace Vehicles.Infrastructure.Persistence.Configurations;

/// <summary>
/// The initial vehicle and body types (fixed ids, inserted by the migration, so re-running it is idempotent). They are
/// starting examples, not a legal classification: more types, renames, deactivation and compatibility changes are data
/// changes made later by platform operators or new migrations.
/// </summary>
internal static class MasterDataSeed
{
    public static readonly Guid Truck = new("01970000-0000-7000-8000-000000000101");
    public static readonly Guid Tractor = new("01970000-0000-7000-8000-000000000102");
    public static readonly Guid Trailer = new("01970000-0000-7000-8000-000000000103");
    public static readonly Guid Van = new("01970000-0000-7000-8000-000000000104");
    public static readonly Guid Pickup = new("01970000-0000-7000-8000-000000000105");
    public static readonly Guid OtherType = new("01970000-0000-7000-8000-000000000199");

    public static readonly Guid Container = new("01970000-0000-7000-8000-000000000201");
    public static readonly Guid Flatbed = new("01970000-0000-7000-8000-000000000202");
    public static readonly Guid Box = new("01970000-0000-7000-8000-000000000203");
    public static readonly Guid Refrigerated = new("01970000-0000-7000-8000-000000000204");
    public static readonly Guid Tanker = new("01970000-0000-7000-8000-000000000205");
    public static readonly Guid Dump = new("01970000-0000-7000-8000-000000000206");
    public static readonly Guid CurtainSide = new("01970000-0000-7000-8000-000000000207");
    public static readonly Guid OtherBody = new("01970000-0000-7000-8000-000000000299");

    public static object[] VehicleTypes =>
    [
        Type(Truck, "TRUCK", "Truck", requiresBody: true, supportsTrailer: true, 10),
        Type(Tractor, "TRACTOR", "Tractor unit", requiresBody: false, supportsTrailer: true, 20),
        Type(Trailer, "TRAILER", "Trailer", requiresBody: true, supportsTrailer: false, 30),
        Type(Van, "VAN", "Van", requiresBody: true, supportsTrailer: false, 40),
        Type(Pickup, "PICKUP", "Pickup", requiresBody: true, supportsTrailer: false, 50),
        Type(OtherType, "OTHER", "Other", requiresBody: false, supportsTrailer: true, 990),
    ];

    public static object[] BodyTypes =>
    [
        Body(Container, "CONTAINER", "Container carrier", 10),
        Body(Flatbed, "FLATBED", "Flatbed", 20),
        Body(Box, "BOX", "Box", 30),
        Body(Refrigerated, "REFRIGERATED", "Refrigerated", 40),
        Body(Tanker, "TANKER", "Tanker", 50),
        Body(Dump, "DUMP", "Dump", 60),
        Body(CurtainSide, "CURTAIN_SIDE", "Curtain side", 70),
        Body(OtherBody, "OTHER", "Other", 990),
    ];

    /// <summary>Which body types each vehicle type may carry. A tractor carries none (the trailer has the body).</summary>
    public static object[] Compatibility =>
    [
        .. Pairs(Truck, Flatbed, Box, Refrigerated, Tanker, Dump, CurtainSide, OtherBody),
        .. Pairs(Trailer, Container, Flatbed, Box, Refrigerated, Tanker, Dump, CurtainSide, OtherBody),
        .. Pairs(Van, Box, Refrigerated, OtherBody),
        .. Pairs(Pickup, Flatbed, Box, OtherBody),
        .. Pairs(OtherType, Container, Flatbed, Box, Refrigerated, Tanker, Dump, CurtainSide, OtherBody),
    ];

    private static object Type(Guid id, string code, string name, bool requiresBody, bool supportsTrailer, int sortOrder) =>
        new { Id = id, Code = code, Name = name, IsActive = true, RequiresBodyType = requiresBody, SupportsTrailer = supportsTrailer, SortOrder = sortOrder };

    private static object Body(Guid id, string code, string name, int sortOrder) =>
        new { Id = id, Code = code, Name = name, IsActive = true, SortOrder = sortOrder };

    private static IEnumerable<object> Pairs(Guid vehicleTypeId, params Guid[] bodyTypeIds) =>
        bodyTypeIds.Select(bodyTypeId => (object)new { VehicleTypeId = vehicleTypeId, VehicleBodyTypeId = bodyTypeId });
}
