using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Addresses;
using Organizations.Domain.Audit;
using Organizations.Domain.Roles;

namespace Organizations.Application.Addresses;

/// <summary>
/// Adds, updates and deletes addresses (ORGANIZATIONS.ADDRESS.MANAGE: OWNER, ADMIN, MANAGER). An organization may have any
/// number of addresses but at most one REGISTERED address; a concurrent second one is caught by a filtered unique index.
/// Deleting removes the row: later modules (for example Shipments) copy address values instead of referencing them.
/// </summary>
public sealed class ManageAddressHandler(
    OrganizationAccessGuard guard,
    IOrganizationAddressRepository addresses,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    IDateTimeProvider clock)
{
    public async Task<Result<OrganizationAddressDto>> AddAsync(Guid organizationId, AddressInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.AddressManage, requireActiveOrganization: true, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<OrganizationAddressDto>(access.Error);
        }

        var parsed = input.Parse();
        if (parsed.IsFailure)
        {
            return Result.Failure<OrganizationAddressDto>(parsed.Error);
        }

        var (type, details) = parsed.Value;
        if (type == AddressType.Registered && await addresses.HasRegisteredAddressAsync(organizationId, exceptAddressId: null, cancellationToken))
        {
            return Result.Failure<OrganizationAddressDto>(OrganizationErrors.RegisteredAddressExists);
        }

        var now = clock.UtcNow;
        var address = OrganizationAddress.Create(organizationId, type, details, now);
        addresses.Add(address);
        auditLog.Add(OrganizationAuditEntry.Record(organizationId, access.Value.UserId, OrganizationAuditAction.AddressAdded, now, targetResourceId: address.Id));

        return await SaveAsync(address, cancellationToken);
    }

    public async Task<Result<OrganizationAddressDto>> UpdateAsync(Guid organizationId, Guid addressId, AddressInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.AddressManage, requireActiveOrganization: true, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<OrganizationAddressDto>(access.Error);
        }

        var address = await addresses.GetAsync(organizationId, addressId, cancellationToken);
        if (address is null)
        {
            return Result.Failure<OrganizationAddressDto>(OrganizationErrors.AddressNotFound);
        }

        var parsed = input.Parse();
        if (parsed.IsFailure)
        {
            return Result.Failure<OrganizationAddressDto>(parsed.Error);
        }

        var (type, details) = parsed.Value;
        if (type == AddressType.Registered && await addresses.HasRegisteredAddressAsync(organizationId, address.Id, cancellationToken))
        {
            return Result.Failure<OrganizationAddressDto>(OrganizationErrors.RegisteredAddressExists);
        }

        var now = clock.UtcNow;
        address.Update(type, details, now);
        auditLog.Add(OrganizationAuditEntry.Record(organizationId, access.Value.UserId, OrganizationAuditAction.AddressUpdated, now, targetResourceId: address.Id));

        return await SaveAsync(address, cancellationToken);
    }

    public async Task<Result> DeleteAsync(Guid organizationId, Guid addressId, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.AddressManage, requireActiveOrganization: true, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure(access.Error);
        }

        var address = await addresses.GetAsync(organizationId, addressId, cancellationToken);
        if (address is null)
        {
            return Result.Failure(OrganizationErrors.AddressNotFound);
        }

        addresses.Remove(address);
        auditLog.Add(OrganizationAuditEntry.Record(organizationId, access.Value.UserId, OrganizationAuditAction.AddressDeleted, clock.UtcNow, targetResourceId: address.Id));

        return SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error ? Result.Failure(error) : Result.Success();
    }

    private async Task<Result<OrganizationAddressDto>> SaveAsync(OrganizationAddress address, CancellationToken cancellationToken) =>
        SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken), OrganizationErrors.RegisteredAddressExists) is { } error
            ? Result.Failure<OrganizationAddressDto>(error)
            : Result.Success(OrganizationAddressDto.From(address));
}
