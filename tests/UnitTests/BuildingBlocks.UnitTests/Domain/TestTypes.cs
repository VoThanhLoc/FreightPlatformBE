using BuildingBlocks.Domain;

namespace BuildingBlocks.UnitTests.Domain;

internal sealed class TestEntity(Guid id) : Entity<Guid>(id);

internal sealed class OtherTestEntity(Guid id) : Entity<Guid>(id);

internal sealed record TestDomainEvent(DateTimeOffset OccurredAt, string Payload) : DomainEvent(OccurredAt);

internal sealed record OtherTestDomainEvent(DateTimeOffset OccurredAt) : DomainEvent(OccurredAt);

internal sealed class TestAggregate(Guid id) : AggregateRoot<Guid>(id)
{
    public void DoSomething(IDomainEvent domainEvent) => RaiseDomainEvent(domainEvent);
}
