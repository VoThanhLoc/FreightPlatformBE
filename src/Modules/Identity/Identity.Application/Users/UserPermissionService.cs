using BuildingBlocks.Application.Abstractions;
using Identity.Application.Abstractions;

namespace Identity.Application.Users;

/// <summary>Server-side permission and session checks used by the API's authentication and authorization layers.</summary>
public sealed class UserPermissionService(IUserRepository users, IUserSessionRepository sessions, IDateTimeProvider clock)
{
    /// <summary>Checked against the database on every evaluation, so granting or revoking a permission or role applies immediately.</summary>
    public async Task<bool> HasPermissionAsync(Guid userId, string permissionCode, CancellationToken cancellationToken)
    {
        var permissions = await users.GetPermissionCodesAsync(userId, cancellationToken);
        return permissions.Contains(permissionCode, StringComparer.Ordinal);
    }

    /// <summary>
    /// The user's current global roles if the session is active and the account is not suspended; null otherwise.
    /// The API replaces the access token's (possibly stale) role claims with these.
    /// </summary>
    public Task<IReadOnlyList<string>?> GetActiveSessionRolesAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken) =>
        sessions.GetActiveSessionRolesAsync(sessionId, userId, clock.UtcNow, cancellationToken);

    public async Task<bool> IsSessionActiveAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken) =>
        await GetActiveSessionRolesAsync(sessionId, userId, cancellationToken) is not null;
}
