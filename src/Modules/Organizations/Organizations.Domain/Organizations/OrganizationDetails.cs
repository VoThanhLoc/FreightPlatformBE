using System.Diagnostics.CodeAnalysis;
using Organizations.Domain.Common;

namespace Organizations.Domain.Organizations;

/// <summary>The editable profile of an organization, validated and normalized.</summary>
public sealed record OrganizationDetails
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 200;
    public const int TaxCodeMinLength = 5;
    public const int TaxCodeMaxLength = 20;

    private OrganizationDetails(string name, OrganizationType type, string? taxCode, string? email, string? phoneNumber)
    {
        Name = name;
        Type = type;
        TaxCode = taxCode;
        Email = email;
        PhoneNumber = phoneNumber;
    }

    public string Name { get; }

    public OrganizationType Type { get; }

    /// <summary>Upper-case letters, digits and dashes, without spaces.</summary>
    public string? TaxCode { get; }

    /// <summary>Normalized (lower-case) contact e-mail.</summary>
    public string? Email { get; }

    /// <summary>Contact phone in E.164 form.</summary>
    public string? PhoneNumber { get; }

    /// <param name="name">Whitespace is collapsed; 2–200 characters.</param>
    /// <param name="type">Must be a defined <see cref="OrganizationType"/>.</param>
    /// <param name="taxCode">Optional; spaces are removed; 5–20 letters, digits or dashes.</param>
    /// <param name="email">Optional contact e-mail.</param>
    /// <param name="phoneNumber">Optional contact phone in international format.</param>
    public static bool TryCreate(
        string? name,
        OrganizationType type,
        string? taxCode,
        string? email,
        string? phoneNumber,
        [NotNullWhen(true)] out OrganizationDetails? details,
        [NotNullWhen(false)] out ValidationFailure? failure)
    {
        details = null;

        var normalizedName = ContactIdentifiers.CollapseWhitespace(name);
        if (normalizedName is null || normalizedName.Length is < NameMinLength or > NameMaxLength)
        {
            failure = new("Organization.NameInvalid", $"The organization name is required and must be {NameMinLength} to {NameMaxLength} characters.");
            return false;
        }

        if (!Enum.IsDefined(type))
        {
            failure = new("Organization.TypeInvalid", "The organization type is not valid.");
            return false;
        }

        string? normalizedTaxCode = null;
        if (!string.IsNullOrWhiteSpace(taxCode))
        {
            normalizedTaxCode = new string(taxCode.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
            if (normalizedTaxCode.Length is < TaxCodeMinLength or > TaxCodeMaxLength
                || !normalizedTaxCode.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            {
                failure = new("Organization.TaxCodeInvalid", $"The tax code must be {TaxCodeMinLength} to {TaxCodeMaxLength} letters, digits or dashes.");
                return false;
            }
        }

        string? normalizedEmail = null;
        if (!string.IsNullOrWhiteSpace(email) && (normalizedEmail = ContactIdentifiers.NormalizeEmail(email)) is null)
        {
            failure = new("Organization.EmailInvalid", "The e-mail address is not valid.");
            return false;
        }

        string? normalizedPhone = null;
        if (!string.IsNullOrWhiteSpace(phoneNumber) && (normalizedPhone = ContactIdentifiers.NormalizePhoneNumber(phoneNumber)) is null)
        {
            failure = new("Organization.PhoneNumberInvalid", "The phone number must be in international format, for example +84901234567.");
            return false;
        }

        details = new OrganizationDetails(normalizedName, type, normalizedTaxCode, normalizedEmail, normalizedPhone);
        failure = null;
        return true;
    }
}
