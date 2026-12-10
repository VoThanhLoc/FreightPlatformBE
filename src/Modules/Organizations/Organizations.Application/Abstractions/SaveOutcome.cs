namespace Organizations.Application.Abstractions;

public enum SaveOutcome
{
    Saved,

    /// <summary>Another request changed the same organization or invitation first (optimistic concurrency).</summary>
    ConcurrencyConflict,

    /// <summary>A unique constraint was violated, for example a concurrent duplicate membership or invitation.</summary>
    UniqueConstraintViolation,
}
