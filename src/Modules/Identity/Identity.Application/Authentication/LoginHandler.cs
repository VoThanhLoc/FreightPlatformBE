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
/// Password sign-in. Every failure before the password is proven correct returns the same generic error and costs one
/// BCrypt verification, so responses do not reveal whether an account exists or is locked.
/// </summary>
public sealed partial class LoginHandler(
    IUserRepository users,
    IUserSessionRepository sessions,
    IIdentityUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IRefreshTokenGenerator refreshTokens,
    IAccessTokenIssuer accessTokens,
    IDateTimeProvider clock,
    IdentityPolicyOptions policy,
    ILogger<LoginHandler> logger)
{
    private const int MaxSaveAttempts = 3;

    public async Task<Result<AuthTokensDto>> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var identifier = AccountIdentifier.Parse(command.Identifier);
        var user = identifier switch
        {
            { Email: { } email } => await users.GetByNormalizedEmailAsync(email.Normalized, cancellationToken),
            { PhoneNumber: { } phone } => await users.GetByNormalizedPhoneNumberAsync(phone.Normalized, cancellationToken),
            _ => null,
        };

        if (user is null || user.IsLockedOut(now))
        {
            passwordHasher.VerifyDummy(command.Password ?? string.Empty);
            if (user is not null)
            {
                LogLockedOutAttempt(user.Id);
            }

            return Result.Failure<AuthTokensDto>(IdentityErrors.InvalidCredentials);
        }

        if (!passwordHasher.Verify(command.Password ?? string.Empty, user.PasswordHash))
        {
            var lockedOut = await FailedSignIn.RecordAsync(users, unitOfWork, user, now, policy, cancellationToken);
            LogFailedLogin(user.Id, lockedOut);
            return Result.Failure<AuthTokensDto>(IdentityErrors.InvalidCredentials);
        }

        var upgradedHash = passwordHasher.NeedsRehash(user.PasswordHash) ? passwordHasher.Hash(command.Password!) : null;
        var refreshToken = refreshTokens.Generate();
        UserSession session;

        // A concurrent update of the account (e.g. a parallel failed attempt) conflicts on its row version: re-read the
        // account and re-check its state, so a lockout or suspension that won the race is honoured.
        for (var attempt = 1; ; attempt++)
        {
            if (user.IsLockedOut(now))
            {
                return Result.Failure<AuthTokensDto>(IdentityErrors.InvalidCredentials);
            }

            // The password is proven correct, so revealing the administrative state is safe.
            if (user.Status != UserStatus.Active)
            {
                return Result.Failure<AuthTokensDto>(IdentityErrors.AccountSuspended);
            }

            user.RecordSuccessfulLogin(now);
            if (upgradedHash is not null)
            {
                user.ChangePasswordHash(upgradedHash, now);
            }

            session = UserSession.Start(
                user.Id,
                DeviceInfo.Create(command.DeviceName, command.DeviceId, command.Client.IpAddress, command.Client.UserAgent),
                refreshToken.Hash,
                now,
                policy.SessionLifetime,
                policy.RefreshTokenLifetime);
            sessions.Add(session);

            var outcome = await unitOfWork.SaveChangesAsync(cancellationToken);
            if (outcome == SaveOutcome.Saved)
            {
                break;
            }

            if (outcome != SaveOutcome.ConcurrencyConflict || attempt == MaxSaveAttempts)
            {
                throw new InvalidOperationException($"Sign-in for user {user.Id} could not be committed: {outcome}.");
            }

            unitOfWork.DiscardChanges();
            user = await users.GetByIdAsync(user.Id, cancellationToken)
                ?? throw new InvalidOperationException("The account disappeared during sign-in.");
        }

        var roles = await users.GetRoleCodesAsync(user.Id, cancellationToken);
        var permissions = await users.GetPermissionCodesAsync(user.Id, cancellationToken);
        var accessToken = accessTokens.Issue(user.Id, session.Id, roles);
        var issued = session.RefreshTokens.Single();

        return Result.Success(new AuthTokensDto(
            "Bearer",
            accessToken.Value,
            accessToken.ExpiresAt,
            refreshToken.Value,
            issued.ExpiresAt,
            session.Id,
            UserDto.From(user, roles, permissions)));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in rejected for user {UserId}: account temporarily locked")]
    private partial void LogLockedOutAttempt(Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Failed sign-in for user {UserId}; locked out: {LockedOut}")]
    private partial void LogFailedLogin(Guid userId, bool lockedOut);
}
