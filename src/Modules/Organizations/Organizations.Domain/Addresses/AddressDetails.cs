using System.Diagnostics.CodeAnalysis;
using Organizations.Domain.Common;

namespace Organizations.Domain.Addresses;

/// <summary>A validated, normalized address with optional contact and coordinates.</summary>
public sealed record AddressDetails
{
    public const int LabelMaxLength = 100;
    public const int LineMaxLength = 200;
    public const int AreaMaxLength = 100;
    public const int PostalCodeMaxLength = 20;
    public const int ContactNameMaxLength = 200;
    public const int CoordinateScale = 6;

    private AddressDetails()
    {
    }

    public string? Label { get; private init; }

    public string AddressLine1 { get; private init; } = string.Empty;

    public string? AddressLine2 { get; private init; }

    public string? Ward { get; private init; }

    public string? District { get; private init; }

    /// <summary>City or province.</summary>
    public string City { get; private init; } = string.Empty;

    public string? PostalCode { get; private init; }

    /// <summary>ISO 3166-1 alpha-2, upper case (for example <c>VN</c>).</summary>
    public string CountryCode { get; private init; } = string.Empty;

    public string? ContactName { get; private init; }

    /// <summary>E.164 form.</summary>
    public string? ContactPhone { get; private init; }

    /// <summary>WGS 84 latitude, rounded to 6 decimals (about 0.1 m). Set together with <see cref="Longitude"/>.</summary>
    public decimal? Latitude { get; private init; }

    public decimal? Longitude { get; private init; }

    public static bool TryCreate(
        string? label,
        string? addressLine1,
        string? addressLine2,
        string? ward,
        string? district,
        string? city,
        string? postalCode,
        string? countryCode,
        string? contactName,
        string? contactPhone,
        decimal? latitude,
        decimal? longitude,
        [NotNullWhen(true)] out AddressDetails? details,
        [NotNullWhen(false)] out ValidationFailure? failure)
    {
        details = null;

        if (!Optional(label, LabelMaxLength, "Address.LabelInvalid", "The label", out var normalizedLabel, out failure)
            || !Optional(addressLine2, LineMaxLength, "Address.LineInvalid", "Address line 2", out var line2, out failure)
            || !Optional(ward, AreaMaxLength, "Address.WardInvalid", "The ward", out var normalizedWard, out failure)
            || !Optional(district, AreaMaxLength, "Address.DistrictInvalid", "The district", out var normalizedDistrict, out failure)
            || !Optional(postalCode, PostalCodeMaxLength, "Address.PostalCodeInvalid", "The postal code", out var normalizedPostalCode, out failure)
            || !Optional(contactName, ContactNameMaxLength, "Address.ContactNameInvalid", "The contact name", out var normalizedContactName, out failure))
        {
            return false;
        }

        var line1 = ContactIdentifiers.CollapseWhitespace(addressLine1);
        if (line1 is null || line1.Length > LineMaxLength)
        {
            failure = new("Address.LineInvalid", $"Address line 1 is required and must be at most {LineMaxLength} characters.");
            return false;
        }

        var normalizedCity = ContactIdentifiers.CollapseWhitespace(city);
        if (normalizedCity is null || normalizedCity.Length > AreaMaxLength)
        {
            failure = new("Address.CityInvalid", $"The city or province is required and must be at most {AreaMaxLength} characters.");
            return false;
        }

        var country = countryCode?.Trim().ToUpperInvariant();
        if (country is not { Length: 2 } || !country.All(char.IsAsciiLetterUpper))
        {
            failure = new("Address.CountryCodeInvalid", "The country code must be a two-letter ISO 3166-1 code, for example VN.");
            return false;
        }

        string? phone = null;
        if (!string.IsNullOrWhiteSpace(contactPhone) && (phone = ContactIdentifiers.NormalizePhoneNumber(contactPhone)) is null)
        {
            failure = new("Address.ContactPhoneInvalid", "The contact phone must be in international format, for example +84901234567.");
            return false;
        }

        if (latitude.HasValue != longitude.HasValue)
        {
            failure = new("Address.CoordinatesIncomplete", "Latitude and longitude must be provided together.");
            return false;
        }

        if (latitude is < -90m or > 90m || longitude is < -180m or > 180m)
        {
            failure = new("Address.CoordinatesOutOfRange", "Latitude must be between -90 and 90 and longitude between -180 and 180.");
            return false;
        }

        details = new AddressDetails
        {
            Label = normalizedLabel,
            AddressLine1 = line1,
            AddressLine2 = line2,
            Ward = normalizedWard,
            District = normalizedDistrict,
            City = normalizedCity,
            PostalCode = normalizedPostalCode,
            CountryCode = country,
            ContactName = normalizedContactName,
            ContactPhone = phone,
            Latitude = latitude.HasValue ? Math.Round(latitude.Value, CoordinateScale, MidpointRounding.AwayFromZero) : null,
            Longitude = longitude.HasValue ? Math.Round(longitude.Value, CoordinateScale, MidpointRounding.AwayFromZero) : null,
        };
        failure = null;
        return true;
    }

    private static bool Optional(string? input, int maxLength, string code, string field, out string? normalized, [NotNullWhen(false)] out ValidationFailure? failure)
    {
        normalized = ContactIdentifiers.CollapseWhitespace(input);
        if (normalized is not null && normalized.Length > maxLength)
        {
            failure = new(code, $"{field} must be at most {maxLength} characters.");
            return false;
        }

        failure = null;
        return true;
    }
}
