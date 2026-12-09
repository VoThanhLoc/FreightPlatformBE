using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Identity.Application.Abstractions;
using Identity.Application.Common;
using Identity.Application.Users;
using Identity.Domain.Users;

namespace Identity.Application.Authentication;

/// <summary>
/// Self-registration. Creates an active, unverified account with a profile and NO roles.
/// Registration necessarily reveals whether an identifier is already registered (409); it is rate limited at the API.
/// </summary>
public sealed class RegisterHandler(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IDateTimeProvider clock)
{
    public async Task<Result<UserDto>> HandleAsync(RegisterCommand command, CancellationToken cancellationToken)
    {
        var hasEmail = !string.IsNullOrWhiteSpace(command.Email);
        var hasPhone = !string.IsNullOrWhiteSpace(command.PhoneNumber);
        if (!hasEmail && !hasPhone)
        {
            return Result.Failure<UserDto>(IdentityErrors.IdentifierRequired);
        }

        EmailAddress? email = null;
        if (hasEmail && !EmailAddress.TryCreate(command.Email, out email))
        {
            return Result.Failure<UserDto>(IdentityErrors.InvalidEmail);
        }

        PhoneNumber? phone = null;
        if (hasPhone && !PhoneNumber.TryCreate(command.PhoneNumber, out phone))
        {
            return Result.Failure<UserDto>(IdentityErrors.InvalidPhoneNumber);
        }

        var fullName = string.Join(' ', (command.FullName ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (fullName.Length is 0 or > UserProfile.FullNameMaxLength)
        {
            return Result.Failure<UserDto>(IdentityErrors.InvalidFullName);
        }

        if (PasswordPolicy.Validate(command.Password, email?.Value, phone?.Normalized) is { } passwordError)
        {
            return Result.Failure<UserDto>(passwordError);
        }

        if (!string.Equals(command.Password, command.ConfirmPassword, StringComparison.Ordinal))
        {
            return Result.Failure<UserDto>(IdentityErrors.PasswordsDoNotMatch);
        }

        if ((email is not null && await users.IsEmailRegisteredAsync(email.Normalized, cancellationToken))
            || (phone is not null && await users.IsPhoneNumberRegisteredAsync(phone.Normalized, cancellationToken)))
        {
            return Result.Failure<UserDto>(IdentityErrors.IdentifierAlreadyRegistered);
        }

        var user = User.Register(email, phone, passwordHasher.Hash(command.Password), fullName, clock.UtcNow);
        users.Add(user);

        // A concurrent registration with the same identifier is caught by the unique index.
        if (await unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.UniqueConstraintViolation)
        {
            return Result.Failure<UserDto>(IdentityErrors.IdentifierAlreadyRegistered);
        }

        return Result.Success(UserDto.From(user, [], []));
    }
}
