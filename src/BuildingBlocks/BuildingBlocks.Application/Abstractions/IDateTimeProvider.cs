namespace BuildingBlocks.Application.Abstractions;

/// <summary>
/// Source of the current time. Application code must use this instead of <see cref="DateTime.UtcNow"/>
/// or <see cref="DateTimeOffset.UtcNow"/> so time-dependent behaviour is testable.
/// </summary>
public interface IDateTimeProvider
{
    /// <summary>The current instant, with a zero (UTC) offset.</summary>
    DateTimeOffset UtcNow { get; }
}
