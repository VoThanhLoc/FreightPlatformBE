namespace Vehicles.Domain.Ownerships;

/// <summary>
/// Ownership record lifecycle:
/// <c>PendingVerification → Verified | Rejected | Cancelled</c>, and <c>Verified → Ended</c> when a transfer is verified.
/// Only <see cref="Verified"/> is legal ownership; a pending claim grants nothing until a platform operator verifies it.
/// </summary>
public enum OwnershipStatus
{
    /// <summary>Claimed, waiting for a platform operator to review the proof.</summary>
    PendingVerification = 1,

    /// <summary>The current, verified owner. At most one per vehicle.</summary>
    Verified = 2,

    Rejected = 3,

    /// <summary>Withdrawn by the requester (or cancelled when the vehicle was decommissioned) before review.</summary>
    Cancelled = 4,

    /// <summary>A formerly verified ownership that ended with a verified transfer. History.</summary>
    Ended = 5,
}
