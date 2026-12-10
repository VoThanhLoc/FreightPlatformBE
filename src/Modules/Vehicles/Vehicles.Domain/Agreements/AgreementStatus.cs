namespace Vehicles.Domain.Agreements;

/// <summary>
/// Agreement lifecycle: <c>Draft → PendingVerification → Active | Rejected</c>; <c>Active → Expired</c> after its end date;
/// <c>Draft | PendingVerification | Active → Terminated</c>. Only a platform operator activates (verifies) an agreement.
/// </summary>
public enum AgreementStatus
{
    Draft = 1,
    PendingVerification = 2,
    Active = 3,

    /// <summary>The end date has passed. Applied when the vehicle is next changed and always reported for reads.</summary>
    Expired = 4,

    Terminated = 5,
    Rejected = 6,
}
