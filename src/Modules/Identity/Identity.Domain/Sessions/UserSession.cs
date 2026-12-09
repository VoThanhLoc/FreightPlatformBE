using BuildingBlocks.Domain;

namespace Identity.Domain.Sessions;

/// <summary>
/// A signed-in session (one device / client) and its refresh-token family. Invariants:
/// <list type="bullet">
/// <item>At most one refresh token of the session is active; rotation revokes the presented token and issues a successor.</item>
/// <item>Presenting an already-rotated token is reuse: the whole session (family) is revoked.</item>
/// <item>A revoked or expired session never issues tokens again.</item>
/// </list>
/// Concurrency: every state change touches the session row (row version), so two concurrent refreshes with the same
/// token cannot both succeed.
/// </summary>
public sealed class UserSession : AggregateRoot<Guid>
{
    private readonly List<RefreshToken> _refreshTokens = [];

    // Used by EF Core when materializing; the remaining properties are set from the database.
    private UserSession(Guid id, Guid userId, DateTimeOffset createdAt, DateTimeOffset expiresAt)
        : base(id)
    {
        UserId = userId;
        CreatedAt = createdAt;
        LastActivityAt = createdAt;
        ExpiresAt = expiresAt;
    }

    private UserSession(Guid id, Guid userId, DeviceInfo device, DateTimeOffset now, DateTimeOffset expiresAt)
        : base(id)
    {
        UserId = userId;
        DeviceName = device.DeviceName;
        DeviceId = device.DeviceId;
        IpAddress = device.IpAddress;
        UserAgent = device.UserAgent;
        CreatedAt = now;
        LastActivityAt = now;
        ExpiresAt = expiresAt;
    }

    public Guid UserId { get; private set; }

    public string? DeviceName { get; private set; }

    public string? DeviceId { get; private set; }

    public string? IpAddress { get; private set; }

    public string? UserAgent { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastActivityAt { get; private set; }

    /// <summary>Absolute end of the session; refresh tokens never outlive it.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public RevocationReason? RevocationReason { get; private set; }

    /// <summary>Optimistic concurrency token (SQL Server rowversion).</summary>
    public byte[] RowVersion { get; private set; } = [];

    /// <summary>The refresh tokens loaded with the session (persistence may load only the relevant subset).</summary>
    public IReadOnlyCollection<RefreshToken> RefreshTokens => _refreshTokens.AsReadOnly();

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;

    /// <summary>Starts a session and issues its first refresh token.</summary>
    public static UserSession Start(
        Guid userId,
        DeviceInfo device,
        byte[] refreshTokenHash,
        DateTimeOffset now,
        TimeSpan sessionLifetime,
        TimeSpan refreshTokenLifetime)
    {
        if (sessionLifetime <= TimeSpan.Zero || refreshTokenLifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(sessionLifetime), "Lifetimes must be positive.");
        }

        var session = new UserSession(Guid.CreateVersion7(), userId, device, now, now + sessionLifetime);
        session._refreshTokens.Add(RefreshToken.Issue(userId, session.Id, refreshTokenHash, now, session.TokenExpiry(now, refreshTokenLifetime), device.IpAddress));
        return session;
    }

    /// <summary>
    /// Presents refresh token <paramref name="presentedTokenId"/> (which must be loaded) and, if valid, rotates it.
    /// A token that was already rotated is:
    /// <list type="bullet">
    /// <item><see cref="RefreshStatus.AlreadyRotated"/> when it was rotated less than <paramref name="reuseGracePeriod"/> ago
    /// (a concurrent or retried request of the same client): rejected, nothing changes, the successor stays valid;</item>
    /// <item><see cref="RefreshStatus.ReuseDetected"/> otherwise (replay of an old token): the whole session is revoked.</item>
    /// </list>
    /// </summary>
    public RefreshResult Refresh(Guid presentedTokenId, byte[] newTokenHash, DateTimeOffset now, TimeSpan refreshTokenLifetime, TimeSpan reuseGracePeriod, string? ip)
    {
        var presented = _refreshTokens.SingleOrDefault(t => t.Id == presentedTokenId)
            ?? throw new InvalidOperationException("The presented refresh token is not loaded with its session.");

        if (presented.IsRevoked)
        {
            if (presented.RevocationReason == Sessions.RevocationReason.Rotated)
            {
                if (!IsActive(now))
                {
                    return RefreshResult.Failed(RefreshStatus.TokenRevoked);
                }

                if (now - presented.RevokedAt!.Value < reuseGracePeriod)
                {
                    return RefreshResult.Failed(RefreshStatus.AlreadyRotated);
                }

                Revoke(now, Sessions.RevocationReason.ReuseDetected, ip);
                return RefreshResult.Failed(RefreshStatus.ReuseDetected);
            }

            return RefreshResult.Failed(RefreshStatus.TokenRevoked);
        }

        if (!IsActive(now))
        {
            return RefreshResult.Failed(RefreshStatus.SessionInactive);
        }

        if (presented.IsExpired(now))
        {
            return RefreshResult.Failed(RefreshStatus.TokenExpired);
        }

        var successor = RefreshToken.Issue(UserId, Id, newTokenHash, now, TokenExpiry(now, refreshTokenLifetime), ip);
        presented.Revoke(now, Sessions.RevocationReason.Rotated, ip, successor.Id);
        _refreshTokens.Add(successor);
        LastActivityAt = now;
        return RefreshResult.Rotated(successor);
    }

    /// <summary>Revokes the session and its active refresh tokens. Idempotent: an already revoked session is unchanged.</summary>
    public void Revoke(DateTimeOffset now, RevocationReason reason, string? ip)
    {
        foreach (var token in _refreshTokens.Where(t => !t.IsRevoked))
        {
            token.Revoke(now, reason, ip);
        }

        if (RevokedAt is not null)
        {
            return;
        }

        RevokedAt = now;
        RevocationReason = reason;
        LastActivityAt = now;
    }

    private DateTimeOffset TokenExpiry(DateTimeOffset now, TimeSpan refreshTokenLifetime)
    {
        var expiry = now + refreshTokenLifetime;
        return expiry < ExpiresAt ? expiry : ExpiresAt;
    }
}
