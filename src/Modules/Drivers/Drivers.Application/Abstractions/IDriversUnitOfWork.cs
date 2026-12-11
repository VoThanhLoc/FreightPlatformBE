namespace Drivers.Application.Abstractions;

/// <summary>Commits the changes of one use case in one transaction.</summary>
public interface IDriversUnitOfWork
{
    Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken);
}
