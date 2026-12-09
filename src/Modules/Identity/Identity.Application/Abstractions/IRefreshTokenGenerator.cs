namespace Identity.Application.Abstractions;

/// <summary>A newly generated refresh token: the raw value (returned to the client once) and its hash (persisted).</summary>
public sealed record GeneratedRefreshToken(string Value, byte[] Hash);

public interface IRefreshTokenGenerator
{
    /// <summary>Generates a cryptographically random refresh token.</summary>
    GeneratedRefreshToken Generate();

    /// <summary>Hashes a presented raw refresh token for look-up. Returns null for values that cannot be a valid token.</summary>
    byte[]? ComputeHash(string refreshToken);
}
