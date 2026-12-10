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
        return await SaveAsync(agreement, loaded.Value.Today, cancellationToken);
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
        return await SaveAsync(agreement, loaded.Value.Today, cancellationToken);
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
        var grant = agreement is null ? null
            : access.ManagerCan(VehiclePermissions.AgreementManage) ? access.Manager
            : VehicleAccess.AgreementPartyGrant(agreement, caller, VehiclePermissions.AgreementManage);
        if (grant is null)
        {
            return Result.Failure<AgreementDto>(Denied(access, agreement, caller));
        }

        if (!grant.IsActive)
        {
            return Result.Failure<AgreementDto>(VehicleErrors.PartyNotActive);
        }

        vehicle.TerminateOperatingAgreement(agreementId, caller.UserId, reason, now);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.AgreementTerminated, now, agreementId));
        return await SaveAsync(agreement!, loaded.Value.Today, cancellationToken);
    }

    /// <summary>One agreement, for the managing party or a party of the agreement (VEHICLES.AGREEMENT.READ).</summary>
    public async Task<Result<AgreementDto>> GetAsync(Guid vehicleId, Guid agreementId, CancellationToken cancellationToken)
    {
        var loaded = await loader.LoadAsync(vehicleId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<AgreementDto>(loaded.Error);
        }

        var (vehicle, caller, access, _) = loaded.Value;
        var agreement = vehicle.FindAgreementOrNull(agreementId);
        if (agreement is null || !(access.ManagerCan(VehiclePermissions.AgreementRead) || VehicleAccess.AgreementPartyGrant(agreement, caller, VehiclePermissions.AgreementRead) is not null))
        {
            return Result.Failure<AgreementDto>(Denied(access, agreement, caller));
        }

        return Result.Success(AgreementDto.From(agreement, loaded.Value.Today));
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
            return Result.Failure<PagedResult<AgreementDto>>(access.IsRelated || vehicle.OperatingAgreements.Any(a => caller.IsOrBelongsTo(a.Operator)) ? VehicleErrors.Forbidden : VehicleErrors.NotFound);
        }

        return Result.Success(visible
            .Where(a => statusFilter is null || a.StatusOn(today) == statusFilter)
            .OrderByDescending(a => a.StartDate).ThenByDescending(a => a.CreatedAt)
            .Select(a => AgreementDto.From(a, today))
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
        return Result.Success(result.Map(item => AgreementDto.From(item.Agreement, today, item.VehicleCode, item.LicensePlate)));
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

    private async Task<Result<AgreementDto>> SaveAsync(VehicleOperatingAgreement agreement, DateOnly today, CancellationToken cancellationToken) =>
        SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<AgreementDto>(error)
            : Result.Success(AgreementDto.From(agreement, today));
}
