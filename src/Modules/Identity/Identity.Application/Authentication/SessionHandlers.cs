using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Identity.Application.Abstractions;
using Identity.Domain.Sessions;

namespace Identity.Application.Authentication;

/// <summary>
/// Signs out the session that owns the presented refresh token. Always succeeds (idempotent): unknown, expired or
/// already revoked tokens are ignored, so the endpoint cannot be used to probe tokens.
/// </summary>
public sealed class LogoutHandler(IUserSessionRepository sessions, IIdentityUnitOfWork unitOfWork, IRefreshTokenGenerator refreshTokens, IDateTimeProvider clock)
{
    private const int MaxAttempts = 3;

    public async Task<Result> HandleAsync(RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        var tokenHash = refreshTokens.ComputeHash(command.RefreshToken);
        if (tokenHash is null)
        {
            return Result.Success();
        }

        // A concurrent change of the session (e.g. a refresh) conflicts on its row version: re-read and revoke again, so a
        // 204 always means the session really is revoked.
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var found = await sessions.FindByRefreshTokenHashAsync(tokenHash, cancellationToken);
            if (found is null || found.Session.RevokedAt is not null)
            {
                return Result.Success();
            }

            found.Session.Revoke(clock.UtcNow, RevocationReason.Logout, command.Client.IpAddress);
            var outcome = await unitOfWork.SaveChangesAsync(cancellationToken);
            if (outcome == SaveOutcome.Saved)
            {
                return Result.Success();
            }

            unitOfWork.DiscardChanges();
        }

        throw new InvalidOperationException("The session could not be revoked because of persistent concurrent changes.");
    }
}

/// <summary>Revokes every active session (and refresh token) of the authenticated user. Revoked rows are kept for audit.</summary>
public sealed class LogoutAllHandler(IUserSessionRepository sessions, IIdentityUnitOfWork unitOfWork, IDateTimeProvider clock)
{
    public async Task<Result> HandleAsync(Guid userId, ClientContext client, CancellationToken cancellationToken)
    {
        await SessionRevocation.RevokeAllAsync(sessions, unitOfWork, userId, clock.UtcNow, RevocationReason.LogoutAll, client.IpAddress, cancellationToken);
        return Result.Success();
    }
}

internal static class SessionRevocation
{
    private const int MaxAttempts = 3;

    /// <summary>Revokes all active sessions of a user, re-reading and retrying if a concurrent change touched one of them or the account.</summary>
    public static async Task RevokeAllAsync(
        IUserSessionRepository sessions,
        IIdentityUnitOfWork unitOfWork,
        Guid userId,
        DateTimeOffset now,
        RevocationReason reason,
        string? ip,
        CancellationToken cancellationToken,
        Func<Task>? applyOtherChanges = null)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (applyOtherChanges is not null)
            {
                await applyOtherChanges();
            }

            foreach (var session in await sessions.GetActiveByUserIdAsync(userId, now, cancellationToken))
            {
                session.Revoke(now, reason, ip);
            }

            var outcome = await unitOfWork.SaveChangesAsync(cancellationToken);
            if (outcome != SaveOutcome.ConcurrencyConflict || attempt == MaxAttempts)
            {
                if (outcome != SaveOutcome.Saved)
                {
                    throw new InvalidOperationException($"Revoking the sessions of user {userId} failed: {outcome}.");
                }

                return;
            }

            unitOfWork.DiscardChanges();
        }
    }
}
