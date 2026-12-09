using Identity.Domain.Users;

namespace Identity.Application.Common;

/// <summary>A sign-in identifier: an e-mail address (contains '@') or an E.164 phone number.</summary>
public sealed record AccountIdentifier(EmailAddress? Email, PhoneNumber? PhoneNumber)
{
    public static AccountIdentifier? Parse(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return null;
        }

        if (identifier.Contains('@', StringComparison.Ordinal))
        {
            return EmailAddress.TryCreate(identifier, out var email) ? new AccountIdentifier(email, null) : null;
        }

        return PhoneNumber.TryCreate(identifier, out var phone) ? new AccountIdentifier(null, phone) : null;
    }
}
