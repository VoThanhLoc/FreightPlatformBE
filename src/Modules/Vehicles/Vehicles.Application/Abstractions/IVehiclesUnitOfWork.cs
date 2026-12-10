namespace Vehicles.Application.Abstractions;

/// <summary>Commits all changes of one use case atomically (one transaction).</summary>
public interface IVehiclesUnitOfWork
{
    Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken);
}
