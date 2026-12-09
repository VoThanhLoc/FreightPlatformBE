using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.DomainEvents;
using BuildingBlocks.Infrastructure.DomainEvents;
using BuildingBlocks.Infrastructure.Time;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildingBlocks.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the business-agnostic infrastructure services shared by all modules:
    /// <see cref="IDateTimeProvider"/> (singleton) and <see cref="IDomainEventDispatcher"/> (scoped).
    /// </summary>
    public static IServiceCollection AddBuildingBlocksInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IDateTimeProvider, DateTimeProvider>();
        services.TryAddScoped<IDomainEventDispatcher, DomainEventDispatcher>();

        return services;
    }
}
