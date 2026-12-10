using BuildingBlocks.Contracts;

namespace Vehicles.Contracts;

/// <summary>
/// A vehicle's current inspection expires soon: the owner should be reminded. Published at most once per reminder;
/// <see cref="IntegrationEvent.EventId"/> is the reminder id, so a consumer that receives it twice must deduplicate on it.
/// Intended consumer: the future Notifications module, which resolves the owner's contact channels (a user directly, or the
/// organization's administrators) and delivers the message. Not published yet: no event bus exists (see docs/business/vehicles.md).
/// </summary>
public sealed record VehicleInspectionExpiringIntegrationEvent : IntegrationEvent
{
    public VehicleInspectionExpiringIntegrationEvent(Guid reminderId, DateTimeOffset occurredAtUtc)
        : base(occurredAtUtc)
    {
        EventId = reminderId;
    }

    public override string EventType => "vehicles.inspection-expiring";

    public required Guid VehicleId { get; init; }

    public required string LicensePlate { get; init; }

    public required Guid InspectionId { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public required int DaysUntilExpiry { get; init; }

    /// <summary><c>USER</c> or <c>ORGANIZATION</c>: the verified owner at the time of publishing.</summary>
    public required string OwnerType { get; init; }

    public required Guid OwnerId { get; init; }
}
