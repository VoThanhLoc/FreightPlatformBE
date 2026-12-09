using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.DomainEvents;
using BuildingBlocks.Domain;
using BuildingBlocks.Infrastructure;
using BuildingBlocks.UnitTests.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.UnitTests.Infrastructure;

public sealed class DependencyInjectionTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 9, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Registrations_resolve_with_scope_validation()
    {
        using var provider = new ServiceCollection()
            .AddBuildingBlocksInfrastructure()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        Assert.NotNull(provider.GetRequiredService<IDateTimeProvider>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>());
    }

    [Fact]
    public void DateTimeProvider_returns_utc_from_the_system_clock()
    {
        using var provider = new ServiceCollection().AddBuildingBlocksInfrastructure().BuildServiceProvider();

        var before = DateTimeOffset.UtcNow;
        var now = provider.GetRequiredService<IDateTimeProvider>().UtcNow;
        var after = DateTimeOffset.UtcNow;

        Assert.Equal(TimeSpan.Zero, now.Offset);
        Assert.InRange(now, before, after);
    }

    [Fact]
    public void DateTimeProvider_uses_a_previously_registered_TimeProvider()
    {
        using var provider = new ServiceCollection()
            .AddSingleton<TimeProvider>(new FixedTimeProvider(FixedNow))
            .AddBuildingBlocksInfrastructure()
            .BuildServiceProvider();

        Assert.Equal(FixedNow, provider.GetRequiredService<IDateTimeProvider>().UtcNow);
    }

    [Fact]
    public async Task Dispatcher_invokes_all_handlers_for_each_event_in_order()
    {
        var log = new List<string>();
        using var provider = new ServiceCollection()
            .AddBuildingBlocksInfrastructure()
            .AddSingleton(log)
            .AddScoped<IDomainEventHandler<TestDomainEvent>, FirstHandler>()
            .AddScoped<IDomainEventHandler<TestDomainEvent>, SecondHandler>()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>();

        IDomainEvent[] events = [new TestDomainEvent(FixedNow, "a"), new OtherTestDomainEvent(FixedNow), new TestDomainEvent(FixedNow, "b")];
        await dispatcher.DispatchAsync(events, CancellationToken.None);

        Assert.Equal(["first:a", "second:a", "first:b", "second:b"], log);
    }

    [Fact]
    public async Task Dispatcher_stops_when_cancellation_is_requested()
    {
        using var provider = new ServiceCollection().AddBuildingBlocksInfrastructure().BuildServiceProvider();
        using var scope = provider.CreateScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => dispatcher.DispatchAsync([new TestDomainEvent(FixedNow, "a")], cts.Token));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FirstHandler(List<string> log) : IDomainEventHandler<TestDomainEvent>
    {
        public Task HandleAsync(TestDomainEvent domainEvent, CancellationToken cancellationToken)
        {
            log.Add($"first:{domainEvent.Payload}");
            return Task.CompletedTask;
        }
    }

    private sealed class SecondHandler(List<string> log) : IDomainEventHandler<TestDomainEvent>
    {
        public Task HandleAsync(TestDomainEvent domainEvent, CancellationToken cancellationToken)
        {
            log.Add($"second:{domainEvent.Payload}");
            return Task.CompletedTask;
        }
    }
}
