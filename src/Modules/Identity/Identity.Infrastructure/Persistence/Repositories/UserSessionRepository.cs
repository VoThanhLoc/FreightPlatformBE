using Identity.Application.Abstractions;
using Identity.Domain.Sessions;
using Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

internal sealed class UserSessionRepository(IdentityDbContext context) : IUserSessionRepository
{
    public async Task<SessionForToken?> FindByRefreshTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken)
    {
        var token = await context.RefreshTokens
            .AsNoTracking()
            .Where(t => t.TokenHash == tokenHash)
            .Select(t => new { t.Id, t.UserSessionId })
            .SingleOrDefaultAsync(cancellationToken);
        if (token is null)
        {
            return null;
        }

        // Only the presented token and the (at most one) active token are needed; a long-lived session can have many rotated tokens.
        var session = await context.UserSessions
            .Include(s => s.RefreshTokens.Where(t => t.Id == token.Id || t.RevokedAt == null))
            .SingleAsync(s => s.Id == token.UserSessionId, cancellationToken);

        return new SessionForToken(session, token.Id);
    }

    public async Task<IReadOnlyList<UserSession>> GetActiveByUserIdAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.UserSessions
            .Include(s => s.RefreshTokens.Where(t => t.RevokedAt == null))
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>?> GetActiveSessionRolesAsync(Guid sessionId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var session = await context.UserSessions
            .AsNoTracking()
            .Where(s => s.Id == sessionId
                && s.UserId == userId
                && s.RevokedAt == null
                && s.ExpiresAt > now
                && context.Users.Any(u => u.Id == userId && u.Status == UserStatus.Active))
            .Select(s => new
            {
                Roles = (from userRole in context.UserRoles
                         join role in context.Roles on userRole.RoleId equals role.Id
                         where userRole.UserId == s.UserId
                         select role.Code).ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return session?.Roles;
    }

    public void Add(UserSession session) => context.UserSessions.Add(session);
}
