using BuildingBlocks.Contracts;

namespace BuildingBlocks.UnitTests.Contracts;

public sealed class IntegrationEventTests
{
    private sealed record SampleIntegrationEvent(DateTimeOffset OccurredAt, Guid ReferenceId) : IntegrationEvent(OccurredAt);

    private sealed record RenamedIntegrationEvent(DateTimeOffset OccurredAt) : IntegrationEvent(OccurredAt)
    {
        public override string EventType => "sample.renamed";

        public override int Version => 2;
    }

    [Fact]
    public void Sets_default_metadata()
    {
        var occurredAt = new DateTimeOffset(2026, 12, 9, 17, 0, 0, TimeSpan.FromHours(7));

        var integrationEvent = new SampleIntegrationEvent(occurredAt, Guid.NewGuid());

        Assert.NotEqual(Guid.Empty, integrationEvent.EventId);
        Assert.Equal(7, integrationEvent.EventId.Version);
        Assert.Equal(TimeSpan.Zero, integrationEvent.OccurredAtUtc.Offset);
        Assert.Equal(occurredAt.UtcDateTime, integrationEvent.OccurredAtUtc.UtcDateTime);
        Assert.Null(integrationEvent.CorrelationId);
        Assert.Equal(typeof(SampleIntegrationEvent).FullName, integrationEvent.EventType);
        Assert.Equal(1, integrationEvent.Version);
    }

    [Fact]
    public void Metadata_can_be_customized()
    {
        var correlationId = Guid.NewGuid();

        var integrationEvent = new RenamedIntegrationEvent(DateTimeOffset.UtcNow) { CorrelationId = correlationId };

        Assert.Equal(correlationId, integrationEvent.CorrelationId);
        Assert.Equal("sample.renamed", integrationEvent.EventType);
        Assert.Equal(2, integrationEvent.Version);
    }
}
