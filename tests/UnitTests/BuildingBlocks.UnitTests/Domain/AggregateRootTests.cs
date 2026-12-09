using BuildingBlocks.Domain;

namespace BuildingBlocks.UnitTests.Domain;

public sealed class AggregateRootTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void New_aggregate_has_no_domain_events()
    {
        var aggregate = new TestAggregate(Guid.NewGuid());

        Assert.Empty(aggregate.DomainEvents);
    }

    [Fact]
    public void Raised_domain_events_are_recorded_in_order()
    {
        var aggregate = new TestAggregate(Guid.NewGuid());
        var first = new TestDomainEvent(Now, "first");
        var second = new OtherTestDomainEvent(Now);

        aggregate.DoSomething(first);
        aggregate.DoSomething(second);

        Assert.Equal([first, second], aggregate.DomainEvents);
    }

    [Fact]
    public void ClearDomainEvents_removes_all_pending_events()
    {
        var aggregate = new TestAggregate(Guid.NewGuid());
        aggregate.DoSomething(new TestDomainEvent(Now, "x"));

        aggregate.ClearDomainEvents();

        Assert.Empty(aggregate.DomainEvents);
    }

    [Fact]
    public void DomainEvents_cannot_be_mutated_from_outside()
    {
        var aggregate = new TestAggregate(Guid.NewGuid());
        aggregate.DoSomething(new TestDomainEvent(Now, "x"));

        var exposed = Assert.IsAssignableFrom<ICollection<IDomainEvent>>(aggregate.DomainEvents);

        Assert.True(exposed.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => exposed.Add(new TestDomainEvent(Now, "y")));
        Assert.Throws<NotSupportedException>(exposed.Clear);
        Assert.Single(aggregate.DomainEvents);
    }

    [Fact]
    public void Raising_a_null_domain_event_throws()
    {
        var aggregate = new TestAggregate(Guid.NewGuid());

        Assert.Throws<ArgumentNullException>(() => aggregate.DoSomething(null!));
    }

    [Fact]
    public void Aggregate_is_accessible_through_non_generic_interface()
    {
        var aggregate = new TestAggregate(Guid.NewGuid());
        aggregate.DoSomething(new TestDomainEvent(Now, "x"));
        IAggregateRoot root = aggregate;

        Assert.Single(root.DomainEvents);
        root.ClearDomainEvents();
        Assert.Empty(aggregate.DomainEvents);
    }
}
