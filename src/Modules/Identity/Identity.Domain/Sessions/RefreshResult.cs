namespace Identity.Domain.Sessions;

public enum RefreshStatus
{
    Rotated,

    /// <summary>The token was rotated moments ago by a concurrent or retried request; rejected without revoking the session.</summary>
    AlreadyRotated,

    /// <summary>A rotated token was replayed after the grace period; the session was revoked.</summary>
    ReuseDetected,
    SessionInactive,
    TokenExpired,
    TokenRevoked,
}

/// <summary>Outcome of presenting a refresh token to its session.</summary>
public sealed record RefreshResult(RefreshStatus Status, RefreshToken? NewToken)
{
    public static RefreshResult Rotated(RefreshToken newToken) => new(RefreshStatus.Rotated, newToken);

    public static RefreshResult Failed(RefreshStatus status) => new(status, null);
}
