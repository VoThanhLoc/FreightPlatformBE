using System.Text;
using BuildingBlocks.Application.Results;

namespace Identity.Application.Common;

/// <summary>
/// Password rules: 8 to 64 characters, at least one letter and one digit, at most 72 UTF-8 bytes (BCrypt's input limit:
/// longer input would be silently truncated), and not equal to the account identifier.
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 64;
    public const int MaxUtf8Bytes = 72;

    public static readonly Error TooShort = Error.Validation("Password.TooShort", $"The password must be at least {MinLength} characters.");
    public static readonly Error TooLong = Error.Validation("Password.TooLong", $"The password must be at most {MaxLength} characters ({MaxUtf8Bytes} bytes).");
    public static readonly Error MissingLetterOrDigit = Error.Validation("Password.MissingLetterOrDigit", "The password must contain at least one letter and one digit.");
    public static readonly Error SameAsIdentifier = Error.Validation("Password.SameAsIdentifier", "The password must not be the same as the e-mail address or phone number.");

    public static Error? Validate(string? password, params string?[] identifiers)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinLength)
        {
            return TooShort;
        }

        if (password.Length > MaxLength || Encoding.UTF8.GetByteCount(password) > MaxUtf8Bytes)
        {
            return TooLong;
        }

        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
        {
            return MissingLetterOrDigit;
        }

        if (identifiers.Any(identifier => !string.IsNullOrEmpty(identifier) && string.Equals(identifier, password, StringComparison.OrdinalIgnoreCase)))
        {
            return SameAsIdentifier;
        }

        return null;
    }
}
