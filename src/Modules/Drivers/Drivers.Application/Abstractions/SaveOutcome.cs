namespace Drivers.Application.Abstractions;

public enum SaveOutcome
{
    Saved,

    /// <summary>Another request changed the same driver, assignment lock or record first (optimistic concurrency).</summary>
    ConcurrencyConflict,

    /// <summary>A unique index was violated, for example a second profile for the same account created concurrently.</summary>
    UniqueConstraintViolation,
}
