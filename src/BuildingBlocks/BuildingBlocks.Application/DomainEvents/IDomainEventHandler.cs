using BuildingBlocks.Domain;

namespace BuildingBlocks.Application.DomainEvents;

/// <summary>
/// Handles one type of domain event within the owning module. Handlers are resolved from dependency injection
/// by the exact event type; a handler for a base type does not receive derived events.
/// </summary>
public interface IDomainEventHandler<in TDomainEvent>
    where TDomainEvent : IDomainEvent
{
    Task HandleAsync(TDomainEvent domainEvent, CancellationToken cancellationToken);
}
