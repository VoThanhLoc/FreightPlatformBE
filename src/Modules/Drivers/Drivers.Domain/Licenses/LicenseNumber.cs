using System.Diagnostics.CodeAnalysis;
using System.Text;
using Drivers.Domain.Common;

namespace Drivers.Domain.Licenses;

/// <summary>
/// Driving licence numbers: normalized to upper-case letters and digits (spaces, dashes and dots ignored), 6 to 20
/// characters with at least one digit. A licence number is personal data: it is never logged, never written to the audit
/// log and shown masked (<see cref="Mask"/>) to organizations.
/// </summary>
public static class LicenseNumber
{
    public const int MinLength = 6;
    public const int MaxLength = 20;

    public static bool TryNormalize(string? value, [NotNullWhen(true)] out string? normalized, [NotNullWhen(false)] out ValidationFailure? failure)
    {
        normalized = null;
        var builder = new StringBuilder();
        foreach (var c in value ?? string.Empty)
        {
            if (c is ' ' or '-' or '.')
            {
                continue;
            }

            if (!char.IsAsciiLetterOrDigit(c))
            {
                builder.Clear();
                break;
            }

            builder.Append(char.ToUpperInvariant(c));
        }

        var candidate = builder.ToString();
        if (candidate.Length is < MinLength or > MaxLength || !candidate.Any(char.IsAsciiDigit))
        {
            failure = new("License.NumberInvalid", $"The licence number must have {MinLength} to {MaxLength} letters and digits (spaces, dashes and dots are ignored), with at least one digit.");
            return false;
        }

        normalized = candidate;
        failure = null;
        return true;
    }

    /// <summary>All but the last four characters replaced, for example <c>••••••••5678</c>.</summary>
    public static string Mask(string number)
    {
        ArgumentNullException.ThrowIfNull(number);
        return number.Length <= 4 ? new string('•', number.Length) : new string('•', number.Length - 4) + number[^4..];
    }
}
