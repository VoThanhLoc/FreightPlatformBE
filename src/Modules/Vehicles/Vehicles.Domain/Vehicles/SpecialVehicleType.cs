namespace Vehicles.Domain.Vehicles;

/// <summary>
/// Special-purpose equipment a shipment may require. Codes: <c>OVERSIZE_OVERWEIGHT</c>, <c>HAZARDOUS_GOODS</c>,
/// <c>VEHICLE_CARRIER</c>, <c>LIVESTOCK</c>, <c>OTHER</c>. A business classification, not a legal permit: permits are
/// documents that a future compliance check verifies.
/// </summary>
public enum SpecialVehicleType
{
    OversizeOverweight = 1,
    HazardousGoods = 2,
    VehicleCarrier = 3,
    Livestock = 4,
    Other = 99,
}
