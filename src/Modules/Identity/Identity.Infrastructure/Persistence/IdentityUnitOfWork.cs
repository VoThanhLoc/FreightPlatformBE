using Identity.Application.Abstractions;
using Identity.Domain.Sessions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence;

internal sealed class IdentityUnitOfWork(IdentityDbContext context) : IIdentityUnitOfWork
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public async Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
    {
        VersionSessionsWithChangedTokens();

        try
        {
            // SaveChanges runs all inserts/updates of the use case in one transaction.
            await context.SaveChangesAsync(cancellationToken);
            return SaveOutcome.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            return SaveOutcome.ConcurrencyConflict;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return SaveOutcome.UniqueConstraintViolation;
        }
    }

    public void DiscardChanges() => context.ChangeTracker.Clear();

    /// <summary>
    /// <see cref="UserSession"/> is the aggregate root of its refresh tokens: any token change (rotation, revocation) must
    /// also update the session row, so its row version detects concurrent changes. Normally a session property changes too
    /// (LastActivityAt, RevokedAt); this makes the guarantee unconditional.
    /// </summary>
    private void VersionSessionsWithChangedTokens()
    {
        context.ChangeTracker.DetectChanges();
        var changedSessionIds = context.ChangeTracker.Entries<RefreshToken>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .Select(entry => entry.Entity.UserSessionId)
            .ToHashSet();

        foreach (var session in context.ChangeTracker.Entries<UserSession>())
        {
            if (session.State == EntityState.Unchanged && changedSessionIds.Contains(session.Entity.Id))
            {
                session.State = EntityState.Modified;
            }
        }
    }
}
