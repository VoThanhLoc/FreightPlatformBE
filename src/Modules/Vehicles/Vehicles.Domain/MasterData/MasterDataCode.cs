using BuildingBlocks.Domain;

namespace Vehicles.Domain.MasterData;

/// <summary>Master-data codes: 2–40 upper-case letters, digits or underscores (for example <c>CURTAIN_SIDE</c>).</summary>
public static class MasterDataCode
{
    public static string? Normalize(string? code)
    {
        var value = code?.Trim().ToUpperInvariant();
        return string.IsNullOrEmpty(value) || value.Length is < 2 or > 40 || !value.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_')
            ? null
            : value;
    }

    internal static string Require(string code) =>
        Normalize(code) ?? throw new DomainException("MasterData.CodeInvalid", "A master-data code must be 2 to 40 upper-case letters, digits or underscores.");
}
