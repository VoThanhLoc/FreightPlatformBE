namespace Identity.Domain.Users;

/// <summary>
/// A phone number in international E.164 form (<c>+</c> followed by 8 to 15 digits, no leading zero).
/// Spaces, dashes, dots and parentheses are ignored, and a leading <c>00</c> is accepted as <c>+</c>.
/// National formats are rejected because they are ambiguous without a country.
/// </summary>
public sealed record PhoneNumber
{
    public const int MaxLength = 16;

    private PhoneNumber(string normalized) => Normalized = normalized;

    /// <summary>E.164 form, for example <c>+84901234567</c>. Also used as the stored value.</summary>
    public string Normalized { get; }

    public static bool TryCreate(string? input, out PhoneNumber? phoneNumber)
    {
        phoneNumber = null;
        if (string.IsNullOrWhiteSpace(input) || input.Length > 32)
        {
            return false;
        }

        var compact = new string(input.Where(c => c is not (' ' or '-' or '.' or '(' or ')')).ToArray());
        if (compact.StartsWith("00", StringComparison.Ordinal))
        {
            compact = "+" + compact[2..];
        }

        if (compact.Length < 9 || compact.Length > MaxLength || compact[0] != '+' || compact[1] == '0'
            || !compact.Skip(1).All(char.IsAsciiDigit))
        {
            return false;
        }

        phoneNumber = new PhoneNumber(compact);
        return true;
    }

    public static string? Normalize(string? input) => TryCreate(input, out var phone) ? phone!.Normalized : null;
}
