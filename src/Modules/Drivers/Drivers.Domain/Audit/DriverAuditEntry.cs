using BuildingBlocks.Domain;

namespace Drivers.Domain.Audit;

/// <summary>
/// An append-only record of a sensitive operation on a driver: who did what to which record, and when. Written in the same
/// transaction as the change. Never contains licence numbers, document contents or other personal data.
/// </summary>
public sealed class DriverAuditEntry : Entity<Guid>
{
    public const int DetailsMaxLength = 500;

    private DriverAuditEntry(Guid id, Guid driverId, Guid actorUserId, DriverAuditAction action, Guid? targetResourceId, string? details, DateTimeOffset occurredAt)
        : base(id)
    {
        DriverId = driverId;
        ActorUserId = actorUserId;
        Action = action;
        TargetResourceId = targetResourceId;
        Details = details;
        OccurredAt = occurredAt;
    }

    public Guid DriverId { get; private set; }

    public Guid ActorUserId { get; private set; }

    public DriverAuditAction Action { get; private set; }

    /// <summary>The licence, affiliation, assignment or document affected.</summary>
    public Guid? TargetResourceId { get; private set; }

    /// <summary>Short, non-personal context, for example a status or class code.</summary>
    public string? Details { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static DriverAuditEntry Record(Guid driverId, Guid actorUserId, DriverAuditAction action, DateTimeOffset occurredAt, Guid? targetResourceId = null, string? details = null)
    {
        if (details is { Length: > DetailsMaxLength })
        {
            details = details[..DetailsMaxLength];
        }

        return new DriverAuditEntry(Guid.CreateVersion7(), driverId, actorUserId, action, targetResourceId, details, occurredAt);
    }
}
