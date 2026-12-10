using System.Net.Mail;

namespace Organizations.Domain.Common;

/// <summary>
/// Normalization of e-mail addresses and phone numbers. Deliberately the same rules as the Identity module's
/// <c>EmailAddress</c> and <c>PhoneNumber</c> (which this module must not reference): an invitation recipient is matched
/// against the normalized identifiers of the signed-in Identity account. A parity test guards the two implementations;
/// if they ever diverge, matching fails closed (no match), never open.
/// </summary>
public static class ContactIdentifiers
{
    public const int EmailMaxLength = 254;
    public const int PhoneNumberMaxLength = 16;

    /// <summary>Lower-case invariant form of a syntactically valid address, or null. Dots and plus-tags are preserved.</summary>
    public static string? NormalizeEmail(string? input)
    {
        var value = input?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > EmailMaxLength || value.Any(char.IsWhiteSpace))
        {
            return null;
        }

        if (!MailAddress.TryCreate(value, out var parsed)
            || !string.Equals(parsed.Address, value, StringComparison.Ordinal)
            || !parsed.Host.Contains('.', StringComparison.Ordinal)
            || parsed.Host.StartsWith('.') || parsed.Host.EndsWith('.'))
        {
            return null;
        }

        return value.ToLowerInvariant();
    }

    /// <summary>
    /// E.164 form (<c>+</c> and 8 to 15 digits, no leading zero), or null. Spaces, dashes, dots and parentheses are
    /// ignored and a leading <c>00</c> is accepted as <c>+</c>. National formats are rejected as ambiguous.
    /// </summary>
    public static string? NormalizePhoneNumber(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 32)
        {
            return null;
        }

        var compact = new string(input.Where(c => c is not (' ' or '-' or '.' or '(' or ')')).ToArray());
        if (compact.StartsWith("00", StringComparison.Ordinal))
        {
            compact = "+" + compact[2..];
        }

        if (compact.Length < 9 || compact.Length > PhoneNumberMaxLength || compact[0] != '+' || compact[1] == '0'
            || !compact.Skip(1).All(char.IsAsciiDigit))
        {
            return null;
        }

        return compact;
    }

    /// <summary>Collapses internal whitespace and trims; returns null for null or blank input.</summary>
    public static string? CollapseWhitespace(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        return string.Join(' ', input.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
