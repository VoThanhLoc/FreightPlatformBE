using BuildingBlocks.Domain;

namespace Organizations.Domain.Addresses;

/// <summary>
/// One of an organization's addresses (registered, office, warehouses, ...). An organization can have any number of
/// addresses, but at most one <see cref="AddressType.Registered"/> address (checked by the use case and a filtered unique index).
/// </summary>
public sealed class OrganizationAddress : AggregateRoot<Guid>
{
    // Also used by EF Core when materializing; the remaining properties are set from the database.
    private OrganizationAddress(Guid id, Guid organizationId, AddressType addressType, DateTimeOffset createdAt)
        : base(id)
    {
        OrganizationId = organizationId;
        AddressType = addressType;
        AddressLine1 = string.Empty;
        City = string.Empty;
        CountryCode = string.Empty;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid OrganizationId { get; private set; }

    public AddressType AddressType { get; private set; }

    public string? Label { get; private set; }

    public string AddressLine1 { get; private set; }

    public string? AddressLine2 { get; private set; }

    public string? Ward { get; private set; }

    public string? District { get; private set; }

    public string City { get; private set; }

    public string? PostalCode { get; private set; }

    public string CountryCode { get; private set; }

    public string? ContactName { get; private set; }

    public string? ContactPhone { get; private set; }

    public decimal? Latitude { get; private set; }

    public decimal? Longitude { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static OrganizationAddress Create(Guid organizationId, AddressType addressType, AddressDetails details, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        EnsureDefined(addressType);
        var address = new OrganizationAddress(Guid.CreateVersion7(), organizationId, addressType, now);
        address.Apply(details);
        return address;
    }

    public void Update(AddressType addressType, AddressDetails details, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        EnsureDefined(addressType);
        AddressType = addressType;
        Apply(details);
        UpdatedAt = now;
    }

    private static void EnsureDefined(AddressType addressType)
    {
        if (!Enum.IsDefined(addressType))
        {
            throw new DomainException("Address.TypeInvalid", "The address type is not valid.");
        }
    }

    private void Apply(AddressDetails details)
    {
        Label = details.Label;
        AddressLine1 = details.AddressLine1;
        AddressLine2 = details.AddressLine2;
        Ward = details.Ward;
        District = details.District;
        City = details.City;
        PostalCode = details.PostalCode;
        CountryCode = details.CountryCode;
        ContactName = details.ContactName;
        ContactPhone = details.ContactPhone;
        Latitude = details.Latitude;
        Longitude = details.Longitude;
    }
}
