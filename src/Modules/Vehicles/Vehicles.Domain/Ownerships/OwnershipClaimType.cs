namespace Vehicles.Domain.Ownerships;

/// <summary>
/// How a claim arose. <c>REGISTRATION</c>: the party that registered the vehicle claims it (only while the vehicle has no
/// verified owner). <c>TRANSFER</c>: the verified owner hands the vehicle to a new owner.
/// </summary>
public enum OwnershipClaimType
{
    Registration = 1,
    Transfer = 2,
}
