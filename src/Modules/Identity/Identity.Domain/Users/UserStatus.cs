namespace Identity.Domain.Users;

/// <summary>
/// Administrative account state. Temporary lockout after failed logins is NOT a status: it is derived from
/// <see cref="User.LockoutEnd"/> and expires on its own. Verification state is tracked separately by
/// <see cref="User.EmailVerified"/> and <see cref="User.PhoneVerified"/>.
/// </summary>
public enum UserStatus
{
    /// <summary>The account may sign in.</summary>
    Active = 1,

    /// <summary>Disabled by an administrator; sign-in and token refresh are refused until reactivated.</summary>
    Suspended = 2,
}
