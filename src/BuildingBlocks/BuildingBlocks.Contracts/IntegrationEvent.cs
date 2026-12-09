namespace BuildingBlocks.Contracts;

/// <summary>
/// Base record for integration events: facts published by one module for other modules to react to.
/// Integration events are public contracts. They carry only primitive or contract types (never domain entities),
/// must remain serializable, and must evolve in a backward-compatible way (bump <see cref="Version"/> on breaking changes).
/// </summary>
public abstract record IntegrationEvent
{
    /// <param name="occurredAtUtc">When the underlying fact occurred. Values with a non-zero offset are converted to UTC.</param>
    protected IntegrationEvent(DateTimeOffset occurredAtUtc)
    {
        EventId = Guid.CreateVersion7();
        OccurredAtUtc = occurredAtUtc.ToUniversalTime();
    }

    /// <summary>Unique identifier of this event; consumers use it for idempotency.</summary>
    public Guid EventId { get; init; }

    /// <summary>The UTC instant at which the underlying fact occurred.</summary>
    public DateTimeOffset OccurredAtUtc { get; init; }

    /// <summary>Optional identifier correlating this event with the request or workflow that caused it.</summary>
    public Guid? CorrelationId { get; init; }

    /// <summary>
    /// Stable logical name of the event used for routing and serialization. Defaults to the CLR full type name;
    /// override with a fixed string once the event is published, so renaming the class does not break consumers.
    /// </summary>
    public virtual string EventType => GetType().FullName!;

    /// <summary>Schema version of the event payload. Starts at 1.</summary>
    public virtual int Version => 1;
}
