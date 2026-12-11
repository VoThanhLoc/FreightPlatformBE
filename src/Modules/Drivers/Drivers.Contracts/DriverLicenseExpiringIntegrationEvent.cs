using BuildingBlocks.Contracts;

namespace Drivers.Contracts;

/// <summary>
/// A driver's verified licence expires soon: the driver should be reminded. <see cref="IntegrationEvent.EventId"/> is the
/// reminder id, so a consumer that receives it twice must deduplicate on it. Carries no licence number. Intended consumer:
/// the future Notifications module, which resolves the user's contact channels. Not published yet: no event bus or
/// dispatcher exists (see docs/business/drivers.md).
/// </summary>
public sealed record DriverLicenseExpiringIntegrationEvent : IntegrationEvent
{
    public DriverLicenseExpiringIntegrationEvent(Guid reminderId, DateTimeOffset occurredAtUtc)
        : base(occurredAtUtc)
    {
        EventId = reminderId;
    }

    public override string EventType => "drivers.license-expiring";

    public required Guid DriverId { get; init; }

    /// <summary>The driver's Identity account (the recipient).</summary>
    public required Guid UserId { get; init; }

    public required Guid LicenseId { get; init; }

    /// <summary>Licence class code, for example <c>CE</c>.</summary>
    public required string LicenseClass { get; init; }

    public required DateOnly ExpiresOn { get; init; }

    public required int DaysUntilExpiry { get; init; }
}
