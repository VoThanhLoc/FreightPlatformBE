using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Identity.Application.Abstractions;
using Identity.Application.Common;
using Identity.Domain.Sessions;

namespace Identity.Application.Authentication;

/// <summary>
/// Changes the authenticated user's password. On success every session, including the current one, is revoked in the
/// same transaction: all devices must sign in again with the new password. A wrong current password counts as a failed
/// sign-in (lockout applies), which protects against brute force with a stolen access token.
/// </summary>
public sealed class ChangePasswordHandler(
    IUserRepository users,
    IUserSessionRepository sessions,
    IIdentityUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IDateTimeProvider clock,
    IdentityPolicyOptions policy)
{
    public async Task<Result> HandleAsync(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var user = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return Result.Failure(IdentityErrors.UserNotFound);
        }

        if (user.IsLockedOut(now))
        {
            passwordHasher.VerifyDummy(command.CurrentPassword ?? string.Empty);
            return Result.Failure(IdentityErrors.AccountTemporarilyLocked);
        }

        if (!passwordHasher.Verify(command.CurrentPassword ?? string.Empty, user.PasswordHash))
        {
            await FailedSignIn.RecordAsync(users, unitOfWork, user, now, policy, cancellationToken);
            return Result.Failure(IdentityErrors.InvalidCurrentPassword);
        }

        if (PasswordPolicy.Validate(command.NewPassword, user.Email, user.PhoneNumber) is { } passwordError)
        {
            return Result.Failure(passwordError);
        }

        if (!string.Equals(command.NewPassword, command.ConfirmNewPassword, StringComparison.Ordinal))
        {
            return Result.Failure(IdentityErrors.PasswordsDoNotMatch);
        }

        if (string.Equals(command.NewPassword, command.CurrentPassword, StringComparison.Ordinal))
        {
            return Result.Failure(IdentityErrors.PasswordUnchanged);
        }

        var newHash = passwordHasher.Hash(command.NewPassword);
        await SessionRevocation.RevokeAllAsync(
            sessions,
            unitOfWork,
            user.Id,
            now,
            RevocationReason.PasswordChanged,
            command.Client.IpAddress,
            cancellationToken,
            applyOtherChanges: async () =>
            {
                var tracked = await users.GetByIdAsync(command.UserId, cancellationToken)
                    ?? throw new InvalidOperationException("The user disappeared while changing the password.");
                tracked.ChangePasswordHash(newHash, now);
                tracked.RecordSuccessfulLogin(now);
            });

        return Result.Success();
    }
}
