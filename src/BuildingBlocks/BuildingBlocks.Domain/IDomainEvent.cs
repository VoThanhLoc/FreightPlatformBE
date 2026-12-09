namespace BuildingBlocks.Domain;

/// <summary>
/// Something meaningful that happened inside an aggregate. Domain events are handled within the same module
/// and process; cross-module communication uses integration events from BuildingBlocks.Contracts.
/// </summary>
public interface IDomainEvent
{
    /// <summary>Unique identifier of this event occurrence.</summary>
    Guid EventId { get; }

    /// <summary>The UTC instant at which the event occurred.</summary>
    DateTimeOffset OccurredAtUtc { get; }
}
