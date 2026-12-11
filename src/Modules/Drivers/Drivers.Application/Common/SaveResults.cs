using BuildingBlocks.Application.Results;
using Drivers.Application.Abstractions;

namespace Drivers.Application.Common;

internal static class SaveResults
{
    /// <summary>
    /// Maps a commit outcome: concurrency conflicts become <see cref="DriverErrors.ConcurrentModification"/> (409, the client
    /// reloads and retries), unique violations become <paramref name="onUniqueViolation"/> (or a concurrency conflict: two
    /// requests raced to create the same record or assignment lock).
    /// </summary>
    public static Error? ToError(SaveOutcome outcome, Error? onUniqueViolation = null) => outcome switch
    {
        SaveOutcome.Saved => null,
        SaveOutcome.ConcurrencyConflict => DriverErrors.ConcurrentModification,
        SaveOutcome.UniqueConstraintViolation => onUniqueViolation ?? DriverErrors.ConcurrentModification,
        _ => throw new InvalidOperationException($"Unexpected save outcome {outcome}."),
    };
}
