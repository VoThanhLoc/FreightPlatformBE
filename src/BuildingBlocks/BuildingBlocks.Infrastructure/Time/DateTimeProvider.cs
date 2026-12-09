using BuildingBlocks.Application.Abstractions;

namespace BuildingBlocks.Infrastructure.Time;

/// <summary>
/// <see cref="IDateTimeProvider"/> backed by the framework <see cref="TimeProvider"/>, which tests can replace
/// with a controllable implementation.
/// </summary>
internal sealed class DateTimeProvider(TimeProvider timeProvider) : IDateTimeProvider
{
    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();
}
