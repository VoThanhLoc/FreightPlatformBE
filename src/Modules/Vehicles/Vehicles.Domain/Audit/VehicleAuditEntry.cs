using BuildingBlocks.Domain;

namespace Vehicles.Domain.Audit;

/// <summary>
/// An append-only record of a sensitive operation on a vehicle: who did what to which record, and when. Written in the
/// same transaction as the change it describes. Never contains document contents or secrets.
/// </summary>
public sealed class VehicleAuditEntry : Entity<Guid>
{
    public const int DetailsMaxLength = 500;

    private VehicleAuditEntry(Guid id, Guid vehicleId, Guid actorUserId, VehicleAuditAction action, Guid? targetResourceId, string? details, DateTimeOffset occurredAt)
        : base(id)
    {
        VehicleId = vehicleId;
        ActorUserId = actorUserId;
        Action = action;
        TargetResourceId = targetResourceId;
        Details = details;
        OccurredAt = occurredAt;
    }

    public Guid VehicleId { get; private set; }

    public Guid ActorUserId { get; private set; }

    public VehicleAuditAction Action { get; private set; }

    /// <summary>The ownership, agreement, inspection or document affected.</summary>
    public Guid? TargetResourceId { get; private set; }

    /// <summary>Short, non-secret context, for example a status code.</summary>
    public string? Details { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static VehicleAuditEntry Record(Guid vehicleId, Guid actorUserId, VehicleAuditAction action, DateTimeOffset occurredAt, Guid? targetResourceId = null, string? details = null)
    {
        if (details is { Length: > DetailsMaxLength })
        {
            details = details[..DetailsMaxLength];
        }

        return new VehicleAuditEntry(Guid.CreateVersion7(), vehicleId, actorUserId, action, targetResourceId, details, occurredAt);
    }
}
