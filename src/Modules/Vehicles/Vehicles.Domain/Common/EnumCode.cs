using System.Collections.Concurrent;
using System.Text;

namespace Vehicles.Domain.Common;

/// <summary>
/// The module's external representation of enum values: UPPER_SNAKE_CASE codes (<c>PendingVerification</c> → <c>PENDING_VERIFICATION</c>),
/// used identically in the API and in the database so both speak the business vocabulary.
/// </summary>
public static class EnumCode
{
    private static readonly ConcurrentDictionary<Enum, string> Codes = new();

    public static string ToCode<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        Codes.GetOrAdd(value, static boxed =>
        {
            var name = boxed.ToString();
            var builder = new StringBuilder(name.Length + 8);
            for (var i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]))
                {
                    builder.Append('_');
                }

                builder.Append(char.ToUpperInvariant(name[i]));
            }

            return builder.ToString();
        });

    /// <summary>Parses a code (case-insensitive, surrounding whitespace ignored). Only defined enum values are accepted.</summary>
    public static bool TryParse<TEnum>(string? code, out TEnum value)
        where TEnum : struct, Enum
    {
        var trimmed = code?.Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            foreach (var candidate in Enum.GetValues<TEnum>())
            {
                if (string.Equals(ToCode(candidate), trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    value = candidate;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    /// <summary>Parses a stored code; an unknown value means corrupted data and fails loudly.</summary>
    public static TEnum Parse<TEnum>(string code)
        where TEnum : struct, Enum =>
        TryParse<TEnum>(code, out var value)
            ? value
            : throw new InvalidOperationException($"'{code}' is not a valid {typeof(TEnum).Name} code.");
}
