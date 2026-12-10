using Microsoft.EntityFrameworkCore;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Addresses;

namespace Organizations.Infrastructure.Persistence.Repositories;

internal sealed class OrganizationAddressRepository(OrganizationsDbContext context) : IOrganizationAddressRepository
{
    public Task<OrganizationAddress?> GetAsync(Guid organizationId, Guid addressId, CancellationToken cancellationToken) =>
        context.OrganizationAddresses.SingleOrDefaultAsync(a => a.Id == addressId && a.OrganizationId == organizationId, cancellationToken);

    public Task<bool> HasRegisteredAddressAsync(Guid organizationId, Guid? exceptAddressId, CancellationToken cancellationToken) =>
        context.OrganizationAddresses.AnyAsync(
            a => a.OrganizationId == organizationId && a.AddressType == AddressType.Registered && (exceptAddressId == null || a.Id != exceptAddressId),
            cancellationToken);

    public Task<PagedResult<OrganizationAddress>> ListAsync(Guid organizationId, AddressType? type, PageRequest page, CancellationToken cancellationToken)
    {
        var query = context.OrganizationAddresses.AsNoTracking().Where(a => a.OrganizationId == organizationId);
        if (type is { } addressType)
        {
            query = query.Where(a => a.AddressType == addressType);
        }

        return query.OrderBy(a => a.AddressType).ThenBy(a => a.CreatedAt).ThenBy(a => a.Id).ToPagedAsync(page, cancellationToken);
    }

    public void Add(OrganizationAddress address) => context.OrganizationAddresses.Add(address);

    public void Remove(OrganizationAddress address) => context.OrganizationAddresses.Remove(address);
}
