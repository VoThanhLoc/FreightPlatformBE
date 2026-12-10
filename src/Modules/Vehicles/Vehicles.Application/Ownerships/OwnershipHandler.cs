using BuildingBlocks.Application.Results;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Access;
using Vehicles.Application.Common;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Documents;

namespace Vehicles.Application.Ownerships;

/// <summary>
/// Ownership history, claims and transfers. Claims and transfers are requested by the managing party with
/// VEHICLES.OWNERSHIP.MANAGE (an individual owner, or OWNER/ADMIN of the owning organization) and take effect only after a
/// platform operator verifies them. An operator of the vehicle never gains ownership rights.
/// </summary>
public sealed class OwnershipHandler(
    VehicleContextLoader loader,
    IVehicleDocumentRepository documents,
    PartyDirectory parties,
    IVehicleAuditLog auditLog,
    IVehiclesUnitOfWork unitOfWork)
{
    private static readonly VehicleDocumentType[] ProofTypes = [VehicleDocumentType.OwnershipProof, VehicleDocumentType.VehicleRegistration];

    /// <summary>Full ownership history, newest first (managing party, VEHICLES.VEHICLE.READ).</summary>
    public async Task<Result<PagedResult<OwnershipDto>>> ListHistoryAsync(Guid vehicleId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<OwnershipDto>>(paging.Error);
        }

        var loaded = await loader.LoadAsync(vehicleId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<PagedResult<OwnershipDto>>(loaded.Error);
        }

        if (RequireManagerRead(loaded.Value.Access) is { } error)
        {
            return Result.Failure<PagedResult<OwnershipDto>>(error);
        }

        return Result.Success(loaded.Value.Vehicle.Ownerships
            .OrderByDescending(o => o.OwnershipStartDate).ThenByDescending(o => o.CreatedAt)
            .Select(OwnershipDto.From)
            .ToList()
            .ToPaged(paging.Value));
    }

    /// <summary>The current verified ownership (managing party or operator, VEHICLES.VEHICLE.READ).</summary>
    public async Task<Result<OwnershipDto>> GetCurrentAsync(Guid vehicleId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForReadAsync(vehicleId, VehiclePermissions.VehicleRead, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<OwnershipDto>(loaded.Error);
        }

        return loaded.Value.Vehicle.VerifiedOwnership is { } ownership
            ? Result.Success(OwnershipDto.From(ownership))
            : Result.Failure<OwnershipDto>(VehicleErrors.NoVerifiedOwner);
    }

    /// <summary>A new claim by the registering party while ownership is not verified (for example after a rejection).</summary>
    public async Task<Result<OwnershipDto>> ClaimAsync(ClaimOwnershipCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await loader.ForManagerChangeAsync(command.VehicleId, VehiclePermissions.OwnershipManage, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<OwnershipDto>(loaded.Error);
        }

        var (vehicle, caller, _, now) = loaded.Value;
        if (await VehicleInput.CheckDocumentAsync(documents, vehicle.Id, command.SupportingDocumentId, ProofTypes, cancellationToken) is { } documentError)
        {
            return Result.Failure<OwnershipDto>(documentError);
        }

        var claim = vehicle.ClaimOwnership(vehicle.ManagingParty, command.OwnershipStartDate, command.SupportingDocumentId, caller.UserId, now);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.OwnershipClaimed, now, claim.Id, claim.Owner.ToString()));
        return await SaveAsync(claim, cancellationToken);
    }

    /// <summary>
    /// The verified owner requests a transfer. The new owner (a user or an organization) must exist and be active, checked
    /// through the Identity and Organizations contracts. The current owner stays the owner until the transfer is verified.
    /// </summary>
    public async Task<Result<OwnershipDto>> TransferAsync(TransferOwnershipCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var newOwner = VehicleInput.ParseParty(command.NewOwnerType, command.NewOwnerUserId, command.NewOwnerOrganizationId);
        if (newOwner.IsFailure)
        {
            return Result.Failure<OwnershipDto>(newOwner.Error);
        }

        var loaded = await loader.ForManagerChangeAsync(command.VehicleId, VehiclePermissions.OwnershipManage, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<OwnershipDto>(loaded.Error);
        }

        var (vehicle, caller, _, now) = loaded.Value;
        if (!await parties.ExistsAndActiveAsync(newOwner.Value, cancellationToken))
        {
            return Result.Failure<OwnershipDto>(VehicleErrors.PartyNotFound);
        }

        if (await VehicleInput.CheckDocumentAsync(documents, vehicle.Id, command.SupportingDocumentId, ProofTypes, cancellationToken) is { } documentError)
        {
            return Result.Failure<OwnershipDto>(documentError);
        }

        var transfer = vehicle.RequestOwnershipTransfer(newOwner.Value, command.TransferDate, command.SupportingDocumentId, caller.UserId, now);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.OwnershipTransferRequested, now, transfer.Id, newOwner.Value.ToString()));
        return await SaveAsync(transfer, cancellationToken);
    }

    /// <summary>Withdraws a pending claim or transfer (managing party, VEHICLES.OWNERSHIP.MANAGE).</summary>
    public async Task<Result<OwnershipDto>> WithdrawAsync(Guid vehicleId, Guid ownershipId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForManagerChangeAsync(vehicleId, VehiclePermissions.OwnershipManage, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<OwnershipDto>(loaded.Error);
        }

        var (vehicle, caller, _, now) = loaded.Value;
        if (vehicle.FindOwnershipOrNull(ownershipId) is not { } ownership)
        {
            return Result.Failure<OwnershipDto>(VehicleErrors.OwnershipNotFound);
        }

        vehicle.WithdrawOwnershipClaim(ownershipId, now);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.OwnershipClaimWithdrawn, now, ownershipId));
        return await SaveAsync(ownership, cancellationToken);
    }

    private static Error? RequireManagerRead(VehicleAccess access) =>
        !access.IsRelated ? VehicleErrors.NotFound
        : !access.ManagerCan(VehiclePermissions.VehicleRead) ? VehicleErrors.Forbidden
        : null;

    private async Task<Result<OwnershipDto>> SaveAsync(Domain.Ownerships.VehicleOwnership ownership, CancellationToken cancellationToken) =>
        SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<OwnershipDto>(error)
            : Result.Success(OwnershipDto.From(ownership));
}
