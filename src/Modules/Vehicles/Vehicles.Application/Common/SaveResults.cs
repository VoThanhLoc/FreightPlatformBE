using BuildingBlocks.Application.Results;
using Vehicles.Application.Abstractions;

namespace Vehicles.Application.Common;

internal static class SaveResults
{
    /// <summary>
    /// Maps a commit outcome: concurrency conflicts become <see cref="VehicleErrors.ConcurrentModification"/> (409, the client
    /// reloads and retries), unique violations become <paramref name="onUniqueViolation"/> (or a concurrency conflict when the
    /// use case expects none: two requests raced to create the same record).
    /// </summary>
    public static Error? ToError(SaveOutcome outcome, Error? onUniqueViolation = null) => outcome switch
    {
        SaveOutcome.Saved => null,
        SaveOutcome.ConcurrencyConflict => VehicleErrors.ConcurrentModification,
        SaveOutcome.UniqueConstraintViolation => onUniqueViolation ?? VehicleErrors.ConcurrentModification,
        _ => throw new InvalidOperationException($"Unexpected save outcome {outcome}."),
    };
}
