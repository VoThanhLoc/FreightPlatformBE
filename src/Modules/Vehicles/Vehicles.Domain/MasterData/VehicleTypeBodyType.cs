namespace Vehicles.Domain.MasterData;

/// <summary>Compatibility of a vehicle type with a body type (master data).</summary>
public sealed class VehicleTypeBodyType
{
    internal VehicleTypeBodyType(Guid vehicleTypeId, Guid vehicleBodyTypeId)
    {
        VehicleTypeId = vehicleTypeId;
        VehicleBodyTypeId = vehicleBodyTypeId;
    }

    public Guid VehicleTypeId { get; private set; }

    public Guid VehicleBodyTypeId { get; private set; }
}
