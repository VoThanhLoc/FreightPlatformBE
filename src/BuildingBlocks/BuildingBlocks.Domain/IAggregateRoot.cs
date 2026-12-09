namespace BuildingBlocks.Domain;

/// <summary>
/// Non-generic view of an aggregate root, allowing infrastructure to collect and clear domain events
/// regardless of the aggregate's identifier type.
/// </summary>
public interface IAggregateRoot
{
    /// <summary>Domain events raised by the aggregate that have not yet been dispatched, in the order they were raised.</summary>
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }

    /// <summary>Removes all pending domain events, typically after they have been dispatched.</summary>
    void ClearDomainEvents();
}
