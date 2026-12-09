namespace Identity.Application;

/// <summary>Security policy of the Identity module. Bound from configuration section <c>Identity</c>.</summary>
public sealed class IdentityPolicyOptions
{
    public const string SectionName = "Identity";

    /// <summary>Failed sign-ins before a temporary lockout.</summary>
    public int MaxFailedLoginAttempts { get; set; } = 5;

    public TimeSpan LockoutDuration { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Lifetime of one refresh token (sliding: each rotation issues a new one).</summary>
    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(7);

    /// <summary>
    /// How long after rotation a presented old refresh token is treated as a concurrent or retried request of the same
    /// client (rejected with 409, session kept) rather than as reuse (session revoked). Keep it short: within it, a replay
    /// of a stolen token is rejected but does not revoke the session. Zero disables the grace period (a lost concurrent
    /// race is still never treated as reuse).
    /// </summary>
    public TimeSpan RefreshTokenReuseGracePeriod { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Absolute lifetime of a session; after it the user must sign in again.</summary>
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromDays(30);
}
