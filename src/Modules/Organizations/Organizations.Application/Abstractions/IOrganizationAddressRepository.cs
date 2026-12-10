using Organizations.Application.Common;
using Organizations.Domain.Addresses;

namespace Organizations.Application.Abstractions;

public interface IOrganizationAddressRepository
{
    /// <summary>The address of the organization, tracked; null when it belongs to another organization.</summary>
    Task<OrganizationAddress?> GetAsync(Guid organizationId, Guid addressId, CancellationToken cancellationToken);

    /// <summary>Whether the organization has a registered address other than <paramref name="exceptAddressId"/>.</summary>
    Task<bool> HasRegisteredAddressAsync(Guid organizationId, Guid? exceptAddressId, CancellationToken cancellationToken);

    /// <summary>Addresses of the organization (registered first, then by creation), not tracked.</summary>
    Task<PagedResult<OrganizationAddress>> ListAsync(Guid organizationId, AddressType? type, PageRequest page, CancellationToken cancellationToken);

    void Add(OrganizationAddress address);

    void Remove(OrganizationAddress address);
}
