using Identity.Application.Abstractions;
using Identity.Domain.Users;

namespace Identity.Application.Authentication;

internal static class FailedSignIn
{
    private const int MaxAttempts = 10;

    /// <summary>
    /// Records a failed sign-in. Parallel failures for the same account conflict on the account's row version; each
    /// conflict re-reads the account and records again, so no attempt is lost and lockout cannot be bypassed by sending
    /// guesses concurrently. Returns whether the account is now locked out.
    /// </summary>
    public static async Task<bool> RecordAsync(
        IUserRepository users,
        IIdentityUnitOfWork unitOfWork,
        User user,
        DateTimeOffset now,
        IdentityPolicyOptions policy,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            user.RecordFailedLogin(now, policy.MaxFailedLoginAttempts, policy.LockoutDuration);
            if (await unitOfWork.SaveChangesAsync(cancellationToken) != SaveOutcome.ConcurrencyConflict)
            {
                return user.IsLockedOut(now);
            }

            unitOfWork.DiscardChanges();
            var reloaded = await users.GetByIdAsync(user.Id, cancellationToken);
            if (reloaded is null)
            {
                return false;
            }

            user = reloaded;
        }

        // Extreme contention: the request is rejected anyway (401); the attempt could not be counted.
        return user.IsLockedOut(now);
    }
}
