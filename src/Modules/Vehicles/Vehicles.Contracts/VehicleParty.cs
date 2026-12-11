namespace Vehicles.Contracts;

/// <summary>An owner or operator: <c>USER</c> or <c>ORGANIZATION</c> and its id.</summary>
public sealed record VehicleParty(string PartyType, Guid PartyId);
