namespace Vehicles.Domain.Vehicles;

/// <summary>
/// Licence plate normalization. The stored and compared form is upper-case letters and digits only: spaces, dashes, dots
/// and underscores are separators people type differently (<c>51C-123.45</c>, <c>51c 12345</c> → <c>51C12345</c>).
/// A valid plate has 4–12 characters and at least one letter and one digit. The country-specific layout is not enforced:
/// the registration document, verified by a platform operator, is the authority.
/// </summary>
public static class LicensePlateFormat
{
    public const int MinLength = 4;
    public const int MaxLength = 12;

    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 40)
        {
            return null;
        }

        var characters = input.Trim().ToUpperInvariant().Where(c => c is not (' ' or '-' or '.' or '_')).ToArray();
        if (characters.Length is < MinLength or > MaxLength
            || !characters.All(char.IsAsciiLetterOrDigit)
            || !characters.Any(char.IsAsciiLetter)
            || !characters.Any(char.IsAsciiDigit))
        {
            return null;
        }

        return new string(characters);
    }
}
