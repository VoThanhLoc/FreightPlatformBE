using System.Net.Mail;

namespace Identity.Domain.Users;

/// <summary>An e-mail address as entered (trimmed) plus its normalized form used for uniqueness and look-up.</summary>
public sealed record EmailAddress
{
    public const int MaxLength = 254;

    private EmailAddress(string value, string normalized)
    {
        Value = value;
        Normalized = normalized;
    }

    public string Value { get; }

    /// <summary>Lower-case invariant form. Dots and plus-tags are preserved: they may be significant to the mail provider.</summary>
    public string Normalized { get; }

    public static bool TryCreate(string? input, out EmailAddress? email)
    {
        email = null;
        var value = input?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength || value.Any(char.IsWhiteSpace))
        {
            return false;
        }

        if (!MailAddress.TryCreate(value, out var parsed)
            || !string.Equals(parsed.Address, value, StringComparison.Ordinal)
            || !parsed.Host.Contains('.', StringComparison.Ordinal)
            || parsed.Host.StartsWith('.') || parsed.Host.EndsWith('.'))
        {
            return false;
        }

        email = new EmailAddress(value, value.ToLowerInvariant());
        return true;
    }

    public static string? Normalize(string? input) => TryCreate(input, out var email) ? email!.Normalized : null;
}
