namespace BuildingBlocks.UnitTests.Domain;

public sealed class DomainEventTests
{
    [Fact]
    public void Domain_event_gets_a_unique_version7_identifier()
    {
        var now = DateTimeOffset.UtcNow;
        var a = new TestDomainEvent(now, "a");
        var b = new TestDomainEvent(now, "b");

        Assert.NotEqual(Guid.Empty, a.EventId);
        Assert.NotEqual(a.EventId, b.EventId);
        Assert.Equal(7, a.EventId.Version);
    }

    [Fact]
    public void Occurrence_time_is_normalized_to_utc()
    {
        var local = new DateTimeOffset(2026, 12, 9, 17, 0, 0, TimeSpan.FromHours(7));

        var domainEvent = new TestDomainEvent(local, "x");

        Assert.Equal(TimeSpan.Zero, domainEvent.OccurredAtUtc.Offset);
        Assert.Equal(local.UtcDateTime, domainEvent.OccurredAtUtc.UtcDateTime);
    }
}
