using BuildingBlocks.Domain;

namespace Organizations.Domain.Invitations;

/// <summary>
/// An invitation to join an organization with given roles. Only the SHA-256 hash of the secret token is stored; the token
/// is shown once when the invitation is created. Invariants:
/// <list type="bullet">
/// <item>Every outcome (accepted, rejected, revoked, expired) is terminal: a token can be used at most once.</item>
/// <item>An expired invitation can never be accepted or rejected.</item>
/// <item>At most one pending invitation exists per organization and recipient (enforced by a filtered unique index).</item>
/// </list>
/// Concurrency: a row version makes two concurrent responses to the same invitation conflict.
/// </summary>
public sealed class OrganizationInvitation : AggregateRoot<Guid>
{
    public const int TokenHashLength = 32;
    public static readonly TimeSpan MinimumLifetime = TimeSpan.FromHours(1);
    public static readonly TimeSpan MaximumLifetime = TimeSpan.FromDays(30);

    private readonly List<OrganizationInvitationRole> _roles = [];

    // Used by EF Core when materializing.
    private OrganizationInvitation(Guid id, Guid organizationId, InvitationRecipientType recipientType, string recipientIdentifier, byte[] tokenHash, DateTimeOffset expiresAt, Guid invitedByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        OrganizationId = organizationId;
        RecipientType = recipientType;
        RecipientIdentifier = recipientIdentifier;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        InvitedByUserId = invitedByUserId;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
        Status = InvitationStatus.Pending;
    }

    public Guid OrganizationId { get; private set; }

    public InvitationRecipientType RecipientType { get; private set; }

    /// <summary>Normalized e-mail or E.164 phone number of the intended recipient.</summary>
    public string RecipientIdentifier { get; private set; }

    /// <summary>SHA-256 of the token. Never exposed through the API or logs.</summary>
    public byte[] TokenHash { get; private set; }

    public InvitationStatus Status { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public Guid InvitedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>When the invitation was accepted, rejected, revoked or marked expired.</summary>
    public DateTimeOffset? RespondedAt { get; private set; }

    /// <summary>The account that accepted or rejected the invitation.</summary>
    public Guid? RespondedByUserId { get; private set; }

    public Guid? RevokedByUserId { get; private set; }

    /// <summary>Optimistic concurrency token (SQL Server rowversion).</summary>
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<OrganizationInvitationRole> Roles => _roles.AsReadOnly();

    public InvitationRecipient Recipient => InvitationRecipient.FromStored(RecipientType, RecipientIdentifier);

    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    /// <summary>The status as of <paramref name="now"/>: a pending invitation past its expiry is <see cref="InvitationStatus.Expired"/>.</summary>
    public InvitationStatus StatusAt(DateTimeOffset now) =>
        Status == InvitationStatus.Pending && IsExpired(now) ? InvitationStatus.Expired : Status;

    public static OrganizationInvitation Create(
        Guid organizationId,
        InvitationRecipient recipient,
        byte[] tokenHash,
        IReadOnlyCollection<Guid> roleIds,
        Guid invitedByUserId,
        DateTimeOffset now,
        TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(roleIds);
        if (tokenHash is not { Length: TokenHashLength })
        {
            throw new DomainException("Invitation.TokenHashInvalid", $"An invitation token hash must be {TokenHashLength} bytes.");
        }

        if (lifetime < MinimumLifetime || lifetime > MaximumLifetime)
        {
            throw new DomainException("Invitation.LifetimeInvalid", "The invitation lifetime is outside the allowed range.");
        }

        if (roleIds.Count == 0)
        {
            throw new DomainException("Invitation.RoleRequired", "An invitation needs at least one role.");
        }

        var invitation = new OrganizationInvitation(
            Guid.CreateVersion7(), organizationId, recipient.Type, recipient.Identifier, tokenHash, now + lifetime, invitedByUserId, now);
        foreach (var roleId in roleIds.Distinct())
        {
            invitation._roles.Add(OrganizationInvitationRole.Create(invitation.Id, roleId));
        }

        return invitation;
    }

    public void Accept(Guid userId, DateTimeOffset now)
    {
        EnsurePending(now);
        Respond(InvitationStatus.Accepted, userId, now);
    }

    public void Reject(Guid userId, DateTimeOffset now)
    {
        EnsurePending(now);
        Respond(InvitationStatus.Rejected, userId, now);
    }

    public void Revoke(Guid revokedByUserId, DateTimeOffset now)
    {
        EnsurePending(now);
        Status = InvitationStatus.Revoked;
        RevokedByUserId = revokedByUserId;
        RespondedAt = now;
        UpdatedAt = now;
    }

    /// <summary>Persists expiry of a pending invitation that is past its expiry. Returns whether anything changed.</summary>
    public bool MarkExpiredIfDue(DateTimeOffset now)
    {
        if (Status != InvitationStatus.Pending || !IsExpired(now))
        {
            return false;
        }

        Status = InvitationStatus.Expired;
        RespondedAt = now;
        UpdatedAt = now;
        return true;
    }

    private void EnsurePending(DateTimeOffset now)
    {
        switch (StatusAt(now))
        {
            case InvitationStatus.Pending:
                return;
            case InvitationStatus.Expired:
                throw new DomainException("Invitation.Expired", "The invitation has expired.");
            case InvitationStatus.Accepted:
                throw new DomainException("Invitation.AlreadyAccepted", "The invitation has already been accepted.");
            case InvitationStatus.Rejected:
                throw new DomainException("Invitation.AlreadyRejected", "The invitation has already been rejected.");
            default:
                throw new DomainException("Invitation.Revoked", "The invitation has been revoked.");
        }
    }

    private void Respond(InvitationStatus outcome, Guid userId, DateTimeOffset now)
    {
        Status = outcome;
        RespondedByUserId = userId;
        RespondedAt = now;
        UpdatedAt = now;
    }
}
