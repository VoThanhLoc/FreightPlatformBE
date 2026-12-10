namespace Vehicles.Domain.Agreements;

/// <summary>
/// The operating right an agreement grants. Codes: <c>OWNER_OPERATED</c>, <c>LEASE</c>, <c>AFFILIATION</c>,
/// <c>SERVICE_CONTRACT</c>. See <see cref="AgreementRights"/> for which ones are exclusive.
/// </summary>
public enum AgreementType
{
    /// <summary>The owner operates the vehicle itself. Exclusive.</summary>
    OwnerOperated = 1,

    /// <summary>The operator leases the vehicle and has the exclusive right to operate it for the period.</summary>
    Lease = 2,

    /// <summary>The vehicle is operated under the operator's transport business (for example an individually owned truck affiliated with a transport company). Exclusive.</summary>
    Affiliation = 3,

    /// <summary>Non-exclusive right to operate the vehicle for the operator's jobs; may coexist with other non-exclusive agreements.</summary>
    ServiceContract = 4,
}
