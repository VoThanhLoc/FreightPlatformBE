using BuildingBlocks.Application.Results;
using Identity.Application.Abstractions;
using Identity.Application.Common;
using Identity.Domain.Users;

namespace Identity.Application.Users;

/// <summary>
/// Finds one <b>active</b> account by an exact e-mail address or E.164 phone number, normalized exactly as registration and
/// sign-in normalize them. No name search, no listing. An unknown and a suspended account give the same
/// <see cref="IdentityErrors.UserNotFound"/>, so the lookup reveals nothing about suspended accounts. Who may call it is
/// decided by the host (scoped to a resource the caller manages); a result is only a suggestion: the use case that receives
/// the id re-validates the party.
/// </summary>
public sealed class LookupUserHandler(IUserRepository users)
{
    public async Task<Result<UserLookupDto>> HandleAsync(string? email, string? phoneNumber, CancellationToken cancellationToken)
    {
        if (Parse(email, phoneNumber) is not { } identifier)
        {
            return Result.Failure<UserLookupDto>(IdentityErrors.LookupIdentifierInvalid);
        }

        var user = await users.FindActiveForLookupAsync(identifier, cancellationToken);
        return user is null ? Result.Failure<UserLookupDto>(IdentityErrors.UserNotFound) : Result.Success(user);
    }

    /// <summary>Exactly one identifier, valid for its kind; otherwise null.</summary>
    private static AccountIdentifier? Parse(string? email, string? phoneNumber)
    {
        var hasEmail = !string.IsNullOrWhiteSpace(email);
        var hasPhone = !string.IsNullOrWhiteSpace(phoneNumber);
        if (hasEmail == hasPhone)
        {
            return null;
        }

        if (hasEmail)
        {
            return EmailAddress.TryCreate(email, out var parsedEmail) ? new AccountIdentifier(parsedEmail, null) : null;
        }

        return PhoneNumber.TryCreate(phoneNumber, out var parsedPhone) ? new AccountIdentifier(null, parsedPhone) : null;
    }
}
