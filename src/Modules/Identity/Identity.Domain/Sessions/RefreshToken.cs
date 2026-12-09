using BuildingBlocks.Domain;

namespace Identity.Domain.Sessions;

/// <summary>
/// One refresh token of a session's token family. Only the SHA-256 hash of the token is stored; the raw value is
/// returned to the client once and never persisted.
/// </summary>
public sealed class RefreshToken : Entity<Guid>
{
    public const int TokenHashLength = 32;
    public const int IpAddressMaxLength = 45;

    private RefreshToken(Guid id, Guid userId, Guid userSessionId, byte[] tokenHash, DateTimeOffset createdAt, DateTimeOffset expiresAt, string? createdByIp)
        : base(id)
    {
        UserId = userId;
        UserSessionId = userSessionId;
        TokenHash = tokenHash;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        CreatedByIp = createdByIp;
    }

    public Guid UserId { get; private set; }

    public Guid UserSessionId { get; private set; }

    public byte[] TokenHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public RevocationReason? RevocationReason { get; private set; }

    public Guid? ReplacedByTokenId { get; private set; }

    public string? CreatedByIp { get; private set; }

    public string? RevokedByIp { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    public bool IsActive(DateTimeOffset now) => !IsRevoked && !IsExpired(now);

    internal static RefreshToken Issue(Guid userId, Guid sessionId, byte[] tokenHash, DateTimeOffset now, DateTimeOffset expiresAt, string? ip)
    {
        if (tokenHash is not { Length: TokenHashLength })
        {
            throw new DomainException("RefreshToken.HashInvalid", $"A refresh token hash must be {TokenHashLength} bytes.");
        }

        return new RefreshToken(Guid.CreateVersion7(), userId, sessionId, tokenHash, now, expiresAt, ip);
    }

    internal void Revoke(DateTimeOffset now, RevocationReason reason, string? ip, Guid? replacedByTokenId = null)
    {
        if (IsRevoked)
        {
            return;
        }

        RevokedAt = now;
        RevocationReason = reason;
        RevokedByIp = ip;
        ReplacedByTokenId = replacedByTokenId;
    }
}
