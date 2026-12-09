namespace Identity.Application.Abstractions;

public enum SaveOutcome
{
    Saved,

    /// <summary>Another request changed the same data first (optimistic concurrency).</summary>
    ConcurrencyConflict,

    /// <summary>A unique constraint was violated, e.g. a concurrent registration with the same e-mail.</summary>
    UniqueConstraintViolation,
}

/// <summary>Commits all changes of one use case atomically (one transaction).</summary>
public interface IIdentityUnitOfWork
{
    Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Discards tracked changes and entities, e.g. before retrying after a concurrency conflict.</summary>
    void DiscardChanges();
}
