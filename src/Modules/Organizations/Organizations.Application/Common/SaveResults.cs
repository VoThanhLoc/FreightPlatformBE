using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;

namespace Organizations.Application.Common;

internal static class SaveResults
{
    /// <summary>
    /// Maps a commit outcome: concurrency conflicts become <see cref="OrganizationErrors.ConcurrentModification"/> (409, the
    /// client reloads and retries), unique violations become <paramref name="onUniqueViolation"/> when the use case expects one.
    /// </summary>
    public static Error? ToError(SaveOutcome outcome, Error? onUniqueViolation = null) => outcome switch
    {
        SaveOutcome.Saved => null,
        SaveOutcome.ConcurrencyConflict => OrganizationErrors.ConcurrentModification,
        SaveOutcome.UniqueConstraintViolation when onUniqueViolation is not null => onUniqueViolation,
        _ => throw new InvalidOperationException($"Unexpected save outcome {outcome}."),
    };
}
