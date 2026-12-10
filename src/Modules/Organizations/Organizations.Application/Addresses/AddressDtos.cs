using BuildingBlocks.Application.Results;
using Organizations.Application.Common;
using Organizations.Domain.Addresses;
using Organizations.Domain.Common;

namespace Organizations.Application.Addresses;

public sealed record AddressInput(
    string? AddressType,
    string? Label,
    string? AddressLine1,
    string? AddressLine2,
    string? Ward,
    string? District,
    string? City,
    string? PostalCode,
    string? CountryCode,
    string? ContactName,
    string? ContactPhone,
    decimal? Latitude,
    decimal? Longitude)
{
    internal Result<(AddressType Type, AddressDetails Details)> Parse()
    {
        if (!EnumCode.TryParse<AddressType>(AddressType, out var type))
        {
            return Result.Failure<(AddressType, AddressDetails)>(OrganizationErrors.AddressTypeInvalid);
        }

        return AddressDetails.TryCreate(Label, AddressLine1, AddressLine2, Ward, District, City, PostalCode, CountryCode, ContactName, ContactPhone, Latitude, Longitude, out var details, out var failure)
            ? Result.Success((type, details))
            : Result.Failure<(AddressType, AddressDetails)>(OrganizationErrors.Validation(failure));
    }
}

public sealed record OrganizationAddressDto(
    Guid Id,
    Guid OrganizationId,
    string AddressType,
    string? Label,
    string AddressLine1,
    string? AddressLine2,
    string? Ward,
    string? District,
    string City,
    string? PostalCode,
    string CountryCode,
    string? ContactName,
    string? ContactPhone,
    decimal? Latitude,
    decimal? Longitude,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static OrganizationAddressDto From(OrganizationAddress address) =>
        new(
            address.Id,
            address.OrganizationId,
            EnumCode.ToCode(address.AddressType),
            address.Label,
            address.AddressLine1,
            address.AddressLine2,
            address.Ward,
            address.District,
            address.City,
            address.PostalCode,
            address.CountryCode,
            address.ContactName,
            address.ContactPhone,
            address.Latitude,
            address.Longitude,
            address.CreatedAt,
            address.UpdatedAt);
}
