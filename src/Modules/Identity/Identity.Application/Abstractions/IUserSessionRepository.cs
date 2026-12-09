using Identity.Domain.Sessions;

namespace Identity.Application.Abstractions;

/// <summary>A session loaded for a presented refresh token: the session (with that token and any active token) and the token's id.</summary>
public sealed record SessionForToken(UserSession Session, Guid PresentedTokenId);

public interface IUserSessionRepository
{
    /// <summary>
    /// Finds the session owning the refresh token with <paramref name="tokenHash"/>, loading the presented token and the
    /// session's active tokens, tracked for changes.
    /// </summary>
    Task<SessionForToken?> FindByRefreshTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken);

    /// <summary>Loads all non-revoked sessions of a user with their active tokens, tracked for changes.</summary>
    Task<IReadOnlyList<UserSession>> GetActiveByUserIdAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// The user's current global role codes when the session exists, belongs to the user, is neither revoked nor expired, and
    /// the user is active; otherwise null. One query: used on every authenticated request.
    /// </summary>
    Task<IReadOnlyList<string>?> GetActiveSessionRolesAsync(Guid sessionId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    void Add(UserSession session);
}
