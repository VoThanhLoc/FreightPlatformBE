namespace Organizations.Application.Abstractions;

/// <summary>Commits all changes of one use case atomically (one transaction).</summary>
public interface IOrganizationsUnitOfWork
{
    Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Discards tracked changes and entities.</summary>
    void DiscardChanges();
}
