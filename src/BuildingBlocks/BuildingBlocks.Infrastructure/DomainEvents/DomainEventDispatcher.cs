using System.Collections.Concurrent;
using BuildingBlocks.Application.DomainEvents;
using BuildingBlocks.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Infrastructure.DomainEvents;

/// <summary>
/// Resolves <see cref="IDomainEventHandler{TDomainEvent}"/> implementations from the current DI scope
/// and invokes them sequentially for each event's concrete type.
/// </summary>
internal sealed class DomainEventDispatcher(IServiceProvider serviceProvider) : IDomainEventDispatcher
{
    private static readonly ConcurrentDictionary<Type, HandlerInvoker> Invokers = new();

    public async Task DispatchAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvents);

        foreach (var domainEvent in domainEvents)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var invoker = Invokers.GetOrAdd(
                domainEvent.GetType(),
                static eventType => (HandlerInvoker)Activator.CreateInstance(
                    typeof(HandlerInvoker<>).MakeGenericType(eventType))!);

            await invoker.InvokeAsync(serviceProvider, domainEvent, cancellationToken);
        }
    }

    // Bridges from the runtime event type to the strongly typed handler interface without reflection per call.
    private abstract class HandlerInvoker
    {
        public abstract Task InvokeAsync(IServiceProvider serviceProvider, IDomainEvent domainEvent, CancellationToken cancellationToken);
    }

    private sealed class HandlerInvoker<TDomainEvent> : HandlerInvoker
        where TDomainEvent : IDomainEvent
    {
        public override async Task InvokeAsync(IServiceProvider serviceProvider, IDomainEvent domainEvent, CancellationToken cancellationToken)
        {
            foreach (var handler in serviceProvider.GetServices<IDomainEventHandler<TDomainEvent>>())
            {
                await handler.HandleAsync((TDomainEvent)domainEvent, cancellationToken);
            }
        }
    }
}
