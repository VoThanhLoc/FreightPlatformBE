namespace Identity.Domain.Sessions;

public enum RevocationReason
{
    /// <summary>Refresh token replaced by its successor during rotation (token only).</summary>
    Rotated = 1,

    /// <summary>The user signed out of this session.</summary>
    Logout = 2,

    /// <summary>The user signed out of all sessions.</summary>
    LogoutAll = 3,

    /// <summary>The password was changed; every session must re-authenticate.</summary>
    PasswordChanged = 4,

    /// <summary>A rotated (already used) refresh token was presented again: the token family is compromised.</summary>
    ReuseDetected = 5,

    /// <summary>The account is not allowed to sign in (for example suspended).</summary>
    AccountInactive = 6,
}
