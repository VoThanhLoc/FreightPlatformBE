using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Identity.Application.Abstractions;
using Identity.Application.Common;
using Identity.Application.Users;
using Identity.Domain.Sessions;
using Identity.Domain.Users;
using Microsoft.Extensions.Logging;

namespace Identity.Application.Authentication;

/// <summary>
/// Refresh-token rotation. Each attempt commits in a single transaction, and the session's row version guarantees that
/// at most one request can rotate a given token.
/// <list type="bullet">
/// <item>A request that loses a rotation race (concurrency conflict) re-reads the session and is answered
/// <c>409 Auth.RefreshTokenAlreadyRotated</c>: the winner's new tokens stay valid and the session is NOT revoked.</item>
/// <item>A rotated token presented again within <see cref="IdentityPolicyOptions.RefreshTokenReuseGracePeriod"/> gets the
/// same 409 (client retry or near-simultaneous request).</item>
/// <item>A rotated token presented after the grace period is reuse: the session is revoked (401). If recording the
/// revocation conflicts with a concurrent change, it is retried so detection is never lost.</item>
/// </list>
/// </summary>
public sealed partial class RefreshTokenHandler(
    IUserRepository users,
    IUserSessionRepository sessions,
    IIdentityUnitOfWork unitOfWork,
    IRefreshTokenGenerator refreshTokens,
    IAccessTokenIssuer accessTokens,
    IDateTimeProvider clock,
    IdentityPolicyOptions policy,
    ILogger<RefreshTokenHandler> logger)
{
    private const int MaxAttempts = 3;

    public async Task<Result<AuthTokensDto>> HandleAsync(RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        var tokenHash = refreshTokens.ComputeHash(command.RefreshToken);
        if (tokenHash is null)
        {
            return Result.Failure<AuthTokensDto>(IdentityErrors.InvalidRefreshToken);
        }

        var lostRotationRace = false;
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var (outcome, result, wasRotation) = await TryRefreshAsync(tokenHash, command.Client, lostRotationRace, cancellationToken);
            if (outcome != SaveOutcome.ConcurrencyConflict)
            {
                return result!;
            }

            LogConcurrentRefresh(attempt);
            lostRotationRace |= wasRotation;
            unitOfWork.DiscardChanges();
        }

        // Persistent contention on one session: never report success that was not committed.
        return Result.Failure<AuthTokensDto>(lostRotationRace ? IdentityErrors.RefreshTokenAlreadyRotated : IdentityErrors.InvalidRefreshToken);
    }

    private async Task<(SaveOutcome Outcome, Result<AuthTokensDto>? Result, bool WasRotation)> TryRefreshAsync(
        byte[] tokenHash,
        ClientContext client,
        bool lostRotationRace,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var found = await sessions.FindByRefreshTokenHashAsync(tokenHash, cancellationToken);
        if (found is null)
        {
            return (SaveOutcome.Saved, Result.Failure<AuthTokensDto>(IdentityErrors.InvalidRefreshToken), false);
        }

        var session = found.Session;
        var user = await users.GetByIdAsync(session.UserId, cancellationToken);
        if (user is null || user.Status != UserStatus.Active)
        {
            session.Revoke(now, RevocationReason.AccountInactive, client.IpAddress);
            var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
            return (saved, Result.Failure<AuthTokensDto>(IdentityErrors.InvalidRefreshToken), false);
        }

        // After losing a rotation race, the token we loaded as active was rotated by the winner: that is concurrency,
        // not reuse, whatever the configured grace period.
        var gracePeriod = lostRotationRace ? TimeSpan.MaxValue : policy.RefreshTokenReuseGracePeriod;
        var newToken = refreshTokens.Generate();
        var refresh = session.Refresh(found.PresentedTokenId, newToken.Hash, now, policy.RefreshTokenLifetime, gracePeriod, client.IpAddress);

        switch (refresh.Status)
        {
            case RefreshStatus.ReuseDetected:
            {
                var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
                if (saved == SaveOutcome.Saved)
                {
                    LogReuseDetected(session.UserId, session.Id, client.IpAddress);
                }

                return (saved, Result.Failure<AuthTokensDto>(IdentityErrors.InvalidRefreshToken), false);
            }

            case RefreshStatus.AlreadyRotated:
                LogAlreadyRotated(session.UserId, session.Id);
                return (SaveOutcome.Saved, Result.Failure<AuthTokensDto>(IdentityErrors.RefreshTokenAlreadyRotated), false);

            case RefreshStatus.Rotated:
                break;

            default:
                return (SaveOutcome.Saved, Result.Failure<AuthTokensDto>(IdentityErrors.InvalidRefreshToken), false);
        }

        var outcome = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (outcome != SaveOutcome.Saved)
        {
            return (outcome, null, true);
        }

        var roles = await users.GetRoleCodesAsync(user.Id, cancellationToken);
        var permissions = await users.GetPermissionCodesAsync(user.Id, cancellationToken);
        var accessToken = accessTokens.Issue(user.Id, session.Id, roles);

        return (outcome, Result.Success(new AuthTokensDto(
            "Bearer",
            accessToken.Value,
            accessToken.ExpiresAt,
            newToken.Value,
            refresh.NewToken!.ExpiresAt,
            session.Id,
            UserDto.From(user, roles, permissions))), true);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refresh token reuse detected for user {UserId}; session {SessionId} revoked (client IP {IpAddress})")]
    private partial void LogReuseDetected(Guid userId, Guid sessionId, string? ipAddress);

    [LoggerMessage(Level = LogLevel.Information, Message = "Refresh token of session {SessionId} (user {UserId}) presented again right after rotation; rejected without revoking the session")]
    private partial void LogAlreadyRotated(Guid userId, Guid sessionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Concurrent change of the same session during refresh (attempt {Attempt}); re-reading")]
    private partial void LogConcurrentRefresh(int attempt);
}
