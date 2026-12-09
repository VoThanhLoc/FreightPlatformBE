using BuildingBlocks.Domain;

namespace BuildingBlocks.Application.DomainEvents;

/// <summary>
/// Dispatches domain events to their registered <see cref="IDomainEventHandler{TDomainEvent}"/> implementations.
/// </summary>
public interface IDomainEventDispatcher
{
    /// <summary>
    /// Invokes every handler registered for each event, sequentially and in order. The first handler exception
    /// stops dispatching and propagates to the caller.
    /// </summary>
    Task DispatchAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken cancellationToken);
}
