namespace BuildingBlocks.Domain;

/// <summary>
/// Convenience base record for domain events. The occurrence time is supplied explicitly by the caller
/// (typically from the application's time provider) so the domain never reads the system clock itself.
/// </summary>
public abstract record DomainEvent : IDomainEvent
{
    /// <param name="occurredAtUtc">When the event occurred. Values with a non-zero offset are converted to UTC.</param>
    protected DomainEvent(DateTimeOffset occurredAtUtc)
    {
        EventId = Guid.CreateVersion7();
        OccurredAtUtc = occurredAtUtc.ToUniversalTime();
    }

    public Guid EventId { get; }

    public DateTimeOffset OccurredAtUtc { get; }
}
