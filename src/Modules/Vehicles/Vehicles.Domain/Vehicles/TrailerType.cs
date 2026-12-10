namespace Vehicles.Domain.Vehicles;

/// <summary>Kind of trailer coupled to the vehicle. Codes: <c>SEMI_TRAILER</c>, <c>FULL_TRAILER</c>, <c>OTHER</c>.</summary>
public enum TrailerType
{
    SemiTrailer = 1,
    FullTrailer = 2,
    Other = 99,
}
