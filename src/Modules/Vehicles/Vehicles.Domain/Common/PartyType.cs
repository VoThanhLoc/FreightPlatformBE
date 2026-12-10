namespace Vehicles.Domain.Common;

/// <summary>Who owns or operates a vehicle: an individual user account or an organization. Codes: <c>USER</c>, <c>ORGANIZATION</c>.</summary>
public enum PartyType
{
    User = 1,
    Organization = 2,
}
