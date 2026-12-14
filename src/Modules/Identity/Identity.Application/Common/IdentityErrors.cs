using BuildingBlocks.Application.Results;

namespace Identity.Application.Common;

public static class IdentityErrors
{
    /// <summary>Single generic sign-in failure: does not reveal whether the account exists, the password was wrong or the account is locked.</summary>
    public static readonly Error InvalidCredentials = Error.Unauthorized("Auth.InvalidCredentials", "The identifier or password is incorrect, or the account is temporarily locked.");

    /// <summary>Only returned to an already authenticated user (change password); sign-in uses <see cref="InvalidCredentials"/>.</summary>
    public static readonly Error AccountTemporarilyLocked = Error.Forbidden("Auth.AccountTemporarilyLocked", "Too many failed attempts. Try again later.");

    public static readonly Error AccountSuspended = Error.Forbidden("Auth.AccountSuspended", "This account is suspended.");

    public static readonly Error InvalidRefreshToken = Error.Unauthorized("Auth.InvalidRefreshToken", "The refresh token is invalid, expired or revoked. Sign in again.");

    /// <summary>The token was rotated moments ago by another request of the same client; that request holds the new tokens.</summary>
    public static readonly Error RefreshTokenAlreadyRotated = Error.Conflict("Auth.RefreshTokenAlreadyRotated", "This refresh token was just used by another request. Use the tokens returned to that request.");

    public static readonly Error IdentifierRequired = Error.Validation("Auth.IdentifierRequired", "An e-mail address or a phone number is required.");

    public static readonly Error InvalidEmail = Error.Validation("Auth.InvalidEmail", "The e-mail address is not valid.");

    public static readonly Error InvalidPhoneNumber = Error.Validation("Auth.InvalidPhoneNumber", "The phone number must be in international format, for example +84901234567.");

    public static readonly Error PasswordsDoNotMatch = Error.Validation("Auth.PasswordsDoNotMatch", "The password confirmation does not match.");

    public static readonly Error InvalidFullName = Error.Validation("Auth.InvalidFullName", "Full name is required and must be at most 200 characters.");

    public static readonly Error IdentifierAlreadyRegistered = Error.Conflict("Auth.IdentifierAlreadyRegistered", "An account with this e-mail address or phone number already exists.");

    public static readonly Error InvalidCurrentPassword = Error.Validation("Auth.InvalidCurrentPassword", "The current password is incorrect.");

    public static readonly Error PasswordUnchanged = Error.Validation("Auth.PasswordUnchanged", "The new password must be different from the current password.");

    /// <summary>Also returned by the user lookup for a suspended account, so a lookup never reveals that one exists.</summary>
    public static readonly Error UserNotFound = Error.NotFound("User.NotFound", "The user was not found.");

    public static readonly Error LookupIdentifierInvalid = Error.Validation("User.LookupIdentifierInvalid", "Provide exactly one valid e-mail address or international phone number, for example +84901234567.");
}
