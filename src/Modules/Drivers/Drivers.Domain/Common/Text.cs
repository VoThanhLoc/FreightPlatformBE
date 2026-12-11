namespace Drivers.Domain.Common;

/// <summary>Normalization of free text supplied by clients.</summary>
public static class Text
{
    /// <summary>Trims and collapses runs of whitespace to one space; null when nothing remains.</summary>
    public static string? CollapseWhitespace(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Collapsed text of at most <paramref name="maxLength"/> characters without control characters; false otherwise.</summary>
    public static bool TryOptional(string? value, int maxLength, out string? normalized)
    {
        normalized = CollapseWhitespace(value);
        return normalized is null || (normalized.Length <= maxLength && !normalized.Any(char.IsControl));
    }

    /// <summary>Today's date in UTC: the calendar used for licence, affiliation and assignment dates.</summary>
    public static DateOnly UtcDate(DateTimeOffset instant) => DateOnly.FromDateTime(instant.UtcDateTime);
}
