using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Addresses;
using Organizations.Domain.Common;
using Organizations.Domain.Roles;

namespace Organizations.Application.Addresses;

/// <summary>Reads addresses (ORGANIZATIONS.ADDRESS.READ: every active member).</summary>
public sealed class AddressQueriesHandler(OrganizationAccessGuard guard, IOrganizationAddressRepository addresses)
{
    public async Task<Result<PagedResult<OrganizationAddressDto>>> ListAsync(Guid organizationId, string? type, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.AddressRead, requireActiveOrganization: false, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<PagedResult<OrganizationAddressDto>>(access.Error);
        }

        AddressType? typeFilter = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            if (!EnumCode.TryParse<AddressType>(type, out var parsed))
            {
                return Result.Failure<PagedResult<OrganizationAddressDto>>(OrganizationErrors.AddressTypeInvalid);
            }

            typeFilter = parsed;
        }

        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<OrganizationAddressDto>>(paging.Error);
        }

        var result = await addresses.ListAsync(organizationId, typeFilter, paging.Value, cancellationToken);
        return Result.Success(result.Map(OrganizationAddressDto.From));
    }

    public async Task<Result<OrganizationAddressDto>> GetAsync(Guid organizationId, Guid addressId, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.AddressRead, requireActiveOrganization: false, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<OrganizationAddressDto>(access.Error);
        }

        var address = await addresses.GetAsync(organizationId, addressId, cancellationToken);
        return address is null
            ? Result.Failure<OrganizationAddressDto>(OrganizationErrors.AddressNotFound)
            : Result.Success(OrganizationAddressDto.From(address));
    }
}
