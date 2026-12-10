namespace Organizations.Domain.Invitations;

/// <summary>
/// Invitation lifecycle: <c>Pending → Accepted | Rejected | Revoked | Expired</c>. All outcomes are terminal, so a token
/// works at most once. A pending invitation past its expiry is treated as <see cref="Expired"/> immediately and is
/// persisted as such the next time it is touched.
/// </summary>
public enum InvitationStatus
{
    Pending = 1,
    Accepted = 2,
    Rejected = 3,
    Revoked = 4,
    Expired = 5,
}
