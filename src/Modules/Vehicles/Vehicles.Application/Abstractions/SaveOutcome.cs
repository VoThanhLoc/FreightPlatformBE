namespace Vehicles.Application.Abstractions;

public enum SaveOutcome
{
    Saved,

    /// <summary>Another request changed the same vehicle (or document, agreement, reminder) first (optimistic concurrency).</summary>
    ConcurrencyConflict,

    /// <summary>A unique index was violated, for example a concurrent registration of the same licence plate.</summary>
    UniqueConstraintViolation,
}
