using BuildingBlocks.Domain;

namespace Organizations.Domain.Audit;

/// <summary>
/// An append-only record of a sensitive operation: who did what to which member or resource, and when. Written in the same
/// transaction as the change it describes. Never contains tokens, token hashes or other secrets.
/// </summary>
public sealed class OrganizationAuditEntry : Entity<Guid>
{
    public const int DetailsMaxLength = 500;

    private OrganizationAuditEntry(Guid id, Guid organizationId, Guid actorUserId, OrganizationAuditAction action, Guid? targetUserId, Guid? targetResourceId, string? details, DateTimeOffset occurredAt)
        : base(id)
    {
        OrganizationId = organizationId;
        ActorUserId = actorUserId;
        Action = action;
        TargetUserId = targetUserId;
        TargetResourceId = targetResourceId;
        Details = details;
        OccurredAt = occurredAt;
    }

    public Guid OrganizationId { get; private set; }

    public Guid ActorUserId { get; private set; }

    public OrganizationAuditAction Action { get; private set; }

    /// <summary>The user affected (member, new owner, invitee once known).</summary>
    public Guid? TargetUserId { get; private set; }

    /// <summary>The member, invitation, document or address affected.</summary>
    public Guid? TargetResourceId { get; private set; }

    /// <summary>Short, non-secret context, for example the role code assigned.</summary>
    public string? Details { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static OrganizationAuditEntry Record(
        Guid organizationId,
        Guid actorUserId,
        OrganizationAuditAction action,
        DateTimeOffset occurredAt,
        Guid? targetUserId = null,
        Guid? targetResourceId = null,
        string? details = null)
    {
        if (details is { Length: > DetailsMaxLength })
        {
            details = details[..DetailsMaxLength];
        }

        return new OrganizationAuditEntry(Guid.CreateVersion7(), organizationId, actorUserId, action, targetUserId, targetResourceId, details, occurredAt);
    }
}
