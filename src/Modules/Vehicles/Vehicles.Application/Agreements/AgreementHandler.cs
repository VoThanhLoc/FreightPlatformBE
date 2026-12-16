using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Access;
using Vehicles.Application.Common;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;
using Vehicles.Domain.Documents;

namespace Vehicles.Application.Agreements;

/// <summary>
/// Operating agreements. The owner side is always the vehicle's verified owner (never taken from the request); creating
/// and submitting require VEHICLES.AGREEMENT.MANAGE in the managing party. Either party of an agreement (owner or
/// operator, with VEHICLES.AGREEMENT.MANAGE there) may terminate it. Only a platform operator activates an agreement.
/// </summary>
public sealed class AgreementHandler(
    VehicleContextLoader loader,
    VehicleCallerResolver callers,
    IVehicleReadStore readStore,
    IVehicleDocumentRepository documents,
    PartyDirectory parties,
    IVehicleAuditLog auditLog,
    IVehiclesUnitOfWork unitOfWork,
    IDateTimeProvider clock)
{
    private static readonly VehicleDocumentType[] AgreementDocumentTypes = [VehicleDocumentType.OperatingAgreement];

    public async Task<Result<AgreementDto>> CreateAsync(CreateAgreementCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!EnumCode.TryParse<AgreementType>(command.AgreementType, out var type))
        {
            return Result.Failure<AgreementDto>(VehicleErrors.AgreementTypeInvalid);
        }

        var loaded = await loader.ForManagerChangeAsync(command.VehicleId, VehiclePermissions.AgreementManage, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<AgreementDto>(loaded.Error);
        }

        var (vehicle, caller, _, now) = loaded.Value;
        PartyReference operatorParty;
        if (type == AgreementType.OwnerOperated && command.OperatorType is null && command.OperatorUserId is null && command.OperatorOrganizationId is null)
        {
            operatorParty = vehicle.ManagingParty;
        }
        else
        {
            var parsed = VehicleInput.ParseParty(command.OperatorType, command.OperatorUserId, command.OperatorOrganizationId);
            if (parsed.IsFailure)
            {
                return Result.Failure<AgreementDto>(parsed.Error);
            }

            if (!await parties.ExistsAndActiveAsync(parsed.Value, cancellationToken))
            {
                return Result.Failure<AgreementDto>(VehicleErrors.PartyNotFound);
            }

            operatorParty = parsed.Value;
        }

        if (await VehicleInput.CheckDocumentAsync(documents, vehicle.Id, command.AgreementDocumentId, AgreementDocumentTypes, cancellationToken) is { } documentError)
        {
            return Result.Failure<AgreementDto>(documentError);
        }

        var agreement = vehicle.CreateOperatingAgreement(operatorParty, type, command.StartDate, command.EndDate, command.AgreementDocumentId, caller.UserId, now);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.AgreementCreated, now, agreement.Id, $"{EnumCode.ToCode(type)} {operatorParty}"));
        return await SaveAsync(agreement, loaded.Value, cancellationToken);
    }

    /// <summary>Submits a draft for verification after checking it does not conflict with an active agreement.</summary>
    public async Task<Result<AgreementDto>> SubmitAsync(Guid vehicleId, Guid agreementId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForManagerChangeAsync(vehicleId, VehiclePermissions.AgreementManage, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<AgreementDto>(loaded.Error);
        }

        var (vehicle, caller, _, now) = loaded.Value;
        if (vehicle.FindAgreementOrNull(agreementId) is null)
        {
            return Result.Failure<AgreementDto>(VehicleErrors.AgreementNotFound);
        }

        var agreement = vehicle.SubmitOperatingAgreement(agreementId, now);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.AgreementSubmitted, now, agreement.Id));
        return await SaveAsync(agreement, loaded.Value, cancellationToken);
    }

    public async Task<Result<AgreementDto>> TerminateAsync(Guid vehicleId, Guid agreementId, string? reason, CancellationToken cancellationToken)
    {
        var loaded = await loader.LoadAsync(vehicleId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<AgreementDto>(loaded.Error);
        }

        var (vehicle, caller, access, now) = loaded.Value;
        var agreement = vehicle.FindAgreementOrNull(agreementId);
        var grant = agreement is null ? null : AgreementTermination.GrantFor(agreement, vehicle.ManagingParty, caller);
        if (grant is null)
        {
            return Result.Failure<AgreementDto>(Denied(access, agreement, caller));
        }

        if (!grant.IsActive)
        {
            return Result.Failure<AgreementDto>(VehicleErrors.PartyNotActive);
        }

        // The audit details carry the reason as stored (normalized; null when none was given).
        var terminated = vehicle.TerminateOperatingAgreement(agreementId, caller.UserId, reason, now);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.AgreementTerminated, now, terminated.Id, terminated.TerminationReason));
        return await SaveAsync(agreement!, loaded.Value, cancellationToken);
    }

    /// <summary>One agreement, for the managing party or a party of the agreement (VEHICLES.AGREEMENT.READ).</summary>
    public async Task<Result<AgreementDto>> GetAsync(Guid vehicleId, Guid agreementId, CancellationToken cancellationToken)
    {
        var readable = await LoadReadableAsync(vehicleId, agreementId, cancellationToken);
        return readable.IsFailure
            ? Result.Failure<AgreementDto>(readable.Error)
            : Result.Success(ToDto(readable.Value.Agreement, readable.Value.Context));
    }

    /// <summary>
    /// The recorded history of one agreement, oldest first, for exactly the callers who may read the agreement
    /// (<see cref="GetAsync"/>, with the same 404 and 403 rules). Only audit events of that agreement; facts such as the
    /// rejection reason or expiry are read from the agreement itself.
    /// </summary>
    public async Task<Result<PagedResult<AgreementHistoryEntryDto>>> GetHistoryAsync(Guid vehicleId, Guid agreementId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<AgreementHistoryEntryDto>>(paging.Error);
        }

        var readable = await LoadReadableAsync(vehicleId, agreementId, cancellationToken);
        if (readable.IsFailure)
        {
            return Result.Failure<PagedResult<AgreementHistoryEntryDto>>(readable.Error);
        }

        var entries = await readStore.ListAgreementHistoryAsync(vehicleId, agreementId, paging.Value, cancellationToken);
        return Result.Success(entries.Map(AgreementHistoryEntryDto.From));
    }

    /// <summary>All agreements of the vehicle for the managing party; an operator sees only the agreements it is party to.</summary>
    public async Task<Result<PagedResult<AgreementDto>>> ListForVehicleAsync(Guid vehicleId, string? status, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<AgreementDto>>(paging.Error);
        }

        if (!TryParseStatus(status, out var statusFilter))
        {
            return Result.Failure<PagedResult<AgreementDto>>(VehicleErrors.AgreementStatusInvalid);
        }

        var loaded = await loader.LoadAsync(vehicleId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<PagedResult<AgreementDto>>(loaded.Error);
        }

        var (vehicle, caller, access, _) = loaded.Value;
        var today = loaded.Value.Today;
        var managerView = access.ManagerCan(VehiclePermissions.AgreementRead);
        var visible = vehicle.OperatingAgreements
            .Where(a => managerView || VehicleAccess.AgreementPartyGrant(a, caller, VehiclePermissions.AgreementRead) is not null)
            .ToList();
        if (!managerView && visible.Count == 0)
        {
            // Same relation rule as Denied: a party to any agreement (owner or operator side; the owner side matters after a
            // transfer, when the previous owner is no longer the managing party) gets 403, anyone else 404.
            return Result.Failure<PagedResult<AgreementDto>>(access.IsRelated || vehicle.OperatingAgreements.Any(a => caller.IsOrBelongsTo(a.Owner) || caller.IsOrBelongsTo(a.Operator)) ? VehicleErrors.Forbidden : VehicleErrors.NotFound);
        }

        return Result.Success(visible
            .Where(a => statusFilter is null || a.StatusOn(today) == statusFilter)
            .OrderByDescending(a => a.StartDate).ThenByDescending(a => a.CreatedAt)
            .Select(a => ToDto(a, loaded.Value))
            .ToList()
            .ToPaged(paging.Value));
    }

    /// <summary>
    /// Agreements the caller is party to across vehicles: granted by (<c>OWNER</c>) or held by (<c>OPERATOR</c>) the caller
    /// or an organization where they hold VEHICLES.AGREEMENT.READ.
    /// </summary>
    public async Task<Result<PagedResult<AgreementDto>>> ListMineAsync(string? role, string? status, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<AgreementDto>>(paging.Error);
        }

        if (!TryParseStatus(status, out var statusFilter))
        {
            return Result.Failure<PagedResult<AgreementDto>>(VehicleErrors.AgreementStatusInvalid);
        }

        var normalizedRole = role?.Trim().ToUpperInvariant();
        if (normalizedRole is not (null or "" or "OWNER" or "OPERATOR"))
        {
            return Result.Failure<PagedResult<AgreementDto>>(Error.Validation("Agreement.RoleInvalid", "The role filter must be OWNER or OPERATOR."));
        }

        var today = Text.UtcDate(clock.UtcNow);
        var caller = await callers.ResolveAsync(cancellationToken);
        var readable = caller.PartiesWith(VehiclePermissions.AgreementRead);
        var result = await readStore.ListAgreementsAsync(
            normalizedRole == "OPERATOR" ? [] : readable,
            normalizedRole == "OWNER" ? [] : readable,
            statusFilter,
            today,
            paging.Value,
            cancellationToken);
        return Result.Success(result.Map(item => ToDto(item, caller, today)));
    }

    /// <summary>
    /// The agreement-read rule shared by <see cref="GetAsync"/> and <see cref="GetHistoryAsync"/>: the managing party with
    /// VEHICLES.AGREEMENT.READ, or a party of the agreement (owner or operator side) with it there; otherwise <see cref="Denied"/>.
    /// </summary>
    private async Task<Result<(VehicleOperatingAgreement Agreement, VehicleContext Context)>> LoadReadableAsync(Guid vehicleId, Guid agreementId, CancellationToken cancellationToken)
    {
        var loaded = await loader.LoadAsync(vehicleId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<(VehicleOperatingAgreement, VehicleContext)>(loaded.Error);
        }

        var (vehicle, caller, access, _) = loaded.Value;
        var agreement = vehicle.FindAgreementOrNull(agreementId);
        if (agreement is null || !(access.ManagerCan(VehiclePermissions.AgreementRead) || VehicleAccess.AgreementPartyGrant(agreement, caller, VehiclePermissions.AgreementRead) is not null))
        {
            return Result.Failure<(VehicleOperatingAgreement, VehicleContext)>(Denied(access, agreement, caller));
        }

        return Result.Success((agreement, loaded.Value));
    }

    private static Error Denied(VehicleAccess access, VehicleOperatingAgreement? agreement, VehicleCaller caller) =>
        agreement is null ? (access.IsRelated ? VehicleErrors.AgreementNotFound : VehicleErrors.NotFound)
        : access.IsRelated || caller.IsOrBelongsTo(agreement.Owner) || caller.IsOrBelongsTo(agreement.Operator) ? VehicleErrors.Forbidden
        : VehicleErrors.NotFound;

    private static bool TryParseStatus(string? status, out AgreementStatus? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(status))
        {
            return true;
        }

        if (!EnumCode.TryParse<AgreementStatus>(status, out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private async Task<Result<AgreementDto>> SaveAsync(VehicleOperatingAgreement agreement, VehicleContext context, CancellationToken cancellationToken) =>
        SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<AgreementDto>(error)
            : Result.Success(ToDto(agreement, context));

    /// <summary>An agreement of the loaded vehicle, with <c>CanTerminate</c> evaluated for the caller on the same aggregate (no extra query).</summary>
    private static AgreementDto ToDto(VehicleOperatingAgreement agreement, VehicleContext context) =>
        AgreementDto.From(agreement, context.Today, AgreementTermination.CanTerminate(agreement, context.Vehicle.ManagingParty, context.Vehicle.IsDecommissioned, context.Caller, context.Today));

    /// <summary>A cross-vehicle row: the read store projected the vehicle's managing party and status in the same query.</summary>
    private static AgreementDto ToDto(AgreementListItem item, VehicleCaller caller, DateOnly today) =>
        AgreementDto.From(item.Agreement, today, AgreementTermination.CanTerminate(item.Agreement, item.ManagingParty, item.VehicleDecommissioned, caller, today), item.VehicleCode, item.LicensePlate);
}
