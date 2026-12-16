using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Microsoft.Extensions.Logging;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Access;
using Vehicles.Application.Agreements;
using Vehicles.Application.Common;
using Vehicles.Application.Inspections;
using Vehicles.Application.Ownerships;
using Vehicles.Application.Reminders;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Verification;

/// <summary>
/// Review of ownership claims, operating agreements and inspection records by platform operators. The host exposes these
/// use cases only to the global <c>PLATFORM_ADMIN</c> role (checked against the database on every request); this class
/// additionally refuses a reviewer who requested the record, or who is (or belongs to an organization that is) a party
/// to it. VerifiedAt / VerifiedByUserId are set here from the clock and the access token, never from a client.
/// </summary>
public sealed partial class VerificationHandler(
    IVehicleRepository vehicles,
    IVehicleReadStore readStore,
    VehicleCallerResolver callers,
    IInspectionReminderRepository reminders,
    IVehicleAuditLog auditLog,
    IVehiclesUnitOfWork unitOfWork,
    IDateTimeProvider clock,
    ILogger<VerificationHandler> logger)
{
    public async Task<Result<OwnershipDto>> VerifyOwnershipAsync(Guid vehicleId, Guid ownershipId, CancellationToken cancellationToken) =>
        await ReviewOwnershipAsync(vehicleId, ownershipId, reason: null, cancellationToken);

    public async Task<Result<OwnershipDto>> RejectOwnershipAsync(Guid vehicleId, Guid ownershipId, string? reason, CancellationToken cancellationToken) =>
        RequireReason(reason) is { } error ? Result.Failure<OwnershipDto>(error) : await ReviewOwnershipAsync(vehicleId, ownershipId, reason, cancellationToken);

    public async Task<Result<AgreementDto>> VerifyAgreementAsync(Guid vehicleId, Guid agreementId, CancellationToken cancellationToken) =>
        await ReviewAgreementAsync(vehicleId, agreementId, reason: null, cancellationToken);

    public async Task<Result<AgreementDto>> RejectAgreementAsync(Guid vehicleId, Guid agreementId, string? reason, CancellationToken cancellationToken) =>
        RequireReason(reason) is { } error ? Result.Failure<AgreementDto>(error) : await ReviewAgreementAsync(vehicleId, agreementId, reason, cancellationToken);

    public async Task<Result<InspectionDto>> ApproveInspectionAsync(Guid vehicleId, Guid inspectionId, CancellationToken cancellationToken) =>
        await ReviewInspectionAsync(vehicleId, inspectionId, reason: null, cancellationToken);

    public async Task<Result<InspectionDto>> RejectInspectionAsync(Guid vehicleId, Guid inspectionId, string? reason, CancellationToken cancellationToken) =>
        RequireReason(reason) is { } error ? Result.Failure<InspectionDto>(error) : await ReviewInspectionAsync(vehicleId, inspectionId, reason, cancellationToken);

    public async Task<Result<PagedResult<PendingVerificationDto<OwnershipDto>>>> ListPendingOwnershipsAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        return paging.IsFailure
            ? Result.Failure<PagedResult<PendingVerificationDto<OwnershipDto>>>(paging.Error)
            : Result.Success((await readStore.ListPendingOwnershipsAsync(paging.Value, cancellationToken))
                .Map(p => new PendingVerificationDto<OwnershipDto>(p.Item.VehicleId, p.VehicleCode, p.LicensePlate, OwnershipDto.From(p.Item))));
    }

    /// <summary>
    /// The queue of agreements to review. <c>CanTerminate</c> is evaluated for the reviewer with the ordinary party-based
    /// rule: <c>PLATFORM_ADMIN</c> confers no right to terminate, so it is true only where the reviewer is also an
    /// authorized party (and such a reviewer could not verify that agreement anyway). <c>CanReview</c> is evaluated for
    /// the reviewer with <see cref="AgreementReview.CanReview"/>, the rule verify and reject enforce.
    /// </summary>
    public async Task<Result<PagedResult<AgreementReviewDto>>> ListPendingAgreementsAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<AgreementReviewDto>>(paging.Error);
        }

        var today = Text.UtcDate(clock.UtcNow);
        var reviewer = await callers.ResolveAsync(cancellationToken);
        return Result.Success((await readStore.ListPendingAgreementsAsync(paging.Value, cancellationToken))
            .Map(p => new AgreementReviewDto(
                p.Agreement.VehicleId,
                p.VehicleCode,
                p.LicensePlate,
                AgreementDto.From(p.Agreement, today, AgreementTermination.CanTerminate(p.Agreement, p.ManagingParty, p.VehicleDecommissioned, reviewer, today)),
                AgreementReview.CanReview(p.Agreement, reviewer))));
    }

    /// <summary>
    /// One operating agreement for review, in the same shape as a queue entry, whatever its status now (so a client can
    /// also confirm the outcome of a verify or reject). Needs no relation to the vehicle or the agreement: the host
    /// restricts it to <c>PLATFORM_ADMIN</c>. Errors match verify and reject: 404 <c>Vehicle.NotFound</c> for an unknown
    /// vehicle, 404 <c>Agreement.NotFound</c> for an agreement that does not belong to that vehicle. Read only.
    /// <c>CanReview</c> is computed for the current reviewer exactly as in the queue.
    /// </summary>
    public async Task<Result<AgreementReviewDto>> GetAgreementForReviewAsync(Guid vehicleId, Guid agreementId, CancellationToken cancellationToken)
    {
        var (vehicle, reviewer) = await LoadAsync(vehicleId, cancellationToken);
        if (vehicle?.FindAgreementOrNull(agreementId) is not { } agreement)
        {
            return Result.Failure<AgreementReviewDto>(vehicle is null ? VehicleErrors.NotFound : VehicleErrors.AgreementNotFound);
        }

        var today = Text.UtcDate(clock.UtcNow);
        return Result.Success(new AgreementReviewDto(
            vehicle.Id,
            vehicle.VehicleCode,
            vehicle.LicensePlate,
            AgreementDto.From(agreement, today, AgreementTermination.CanTerminate(agreement, vehicle.ManagingParty, vehicle.IsDecommissioned, reviewer, today)),
            AgreementReview.CanReview(agreement, reviewer)));
    }

    /// <summary>
    /// The recorded history of one operating agreement for review, oldest first, whatever its status. Like
    /// <see cref="GetAgreementForReviewAsync"/>: no relation to the vehicle or the agreement needed (the host restricts it to
    /// <c>PLATFORM_ADMIN</c>), 404 <c>Vehicle.NotFound</c> for an unknown vehicle and 404 <c>Agreement.NotFound</c> for an
    /// agreement that does not belong to that vehicle. Read only.
    /// </summary>
    public async Task<Result<PagedResult<AgreementHistoryEntryDto>>> GetAgreementHistoryForReviewAsync(Guid vehicleId, Guid agreementId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<AgreementHistoryEntryDto>>(paging.Error);
        }

        var vehicle = await vehicles.GetAggregateAsync(vehicleId, cancellationToken);
        if (vehicle?.FindAgreementOrNull(agreementId) is null)
        {
            return Result.Failure<PagedResult<AgreementHistoryEntryDto>>(vehicle is null ? VehicleErrors.NotFound : VehicleErrors.AgreementNotFound);
        }

        var entries = await readStore.ListAgreementHistoryAsync(vehicleId, agreementId, paging.Value, cancellationToken);
        return Result.Success(entries.Map(AgreementHistoryEntryDto.From));
    }

    /// <summary>
    /// Whether verify would currently accept the agreement, and if not why (<see cref="Vehicle.VerificationBlockers"/>), as of
    /// one read of the clock. Judged on the agreement and its vehicle only, never on the caller: whether the caller may review
    /// it is <see cref="AgreementReviewDto.CanReview"/>. Like <see cref="GetAgreementForReviewAsync"/>: no relation to the
    /// vehicle or the agreement needed (the host restricts it to <c>PLATFORM_ADMIN</c>), 404 <c>Vehicle.NotFound</c> for an
    /// unknown vehicle and 404 <c>Agreement.NotFound</c> for an agreement that does not belong to that vehicle, checked
    /// before the evaluation as verify does. Read only: nothing changes, is audited or saved. A hint, not a guarantee.
    /// </summary>
    public async Task<Result<AgreementVerificationEligibilityDto>> GetAgreementVerificationEligibilityAsync(Guid vehicleId, Guid agreementId, CancellationToken cancellationToken)
    {
        var vehicle = await vehicles.GetAggregateAsync(vehicleId, cancellationToken);
        if (vehicle?.FindAgreementOrNull(agreementId) is not { })
        {
            return Result.Failure<AgreementVerificationEligibilityDto>(vehicle is null ? VehicleErrors.NotFound : VehicleErrors.AgreementNotFound);
        }

        var now = clock.UtcNow;
        return Result.Success(AgreementVerificationEligibilityDto.From(vehicle.VerificationBlockers(agreementId, now), now));
    }

    public async Task<Result<PagedResult<PendingVerificationDto<InspectionDto>>>> ListPendingInspectionsAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        var now = clock.UtcNow;
        return paging.IsFailure
            ? Result.Failure<PagedResult<PendingVerificationDto<InspectionDto>>>(paging.Error)
            : Result.Success((await readStore.ListPendingInspectionsAsync(paging.Value, cancellationToken))
                .Map(p => new PendingVerificationDto<InspectionDto>(p.Item.VehicleId, p.VehicleCode, p.LicensePlate, InspectionDto.From(p.Item, now))));
    }

    private async Task<Result<OwnershipDto>> ReviewOwnershipAsync(Guid vehicleId, Guid ownershipId, string? reason, CancellationToken cancellationToken)
    {
        var (vehicle, reviewer) = await LoadAsync(vehicleId, cancellationToken);
        if (vehicle?.FindOwnershipOrNull(ownershipId) is not { } ownership)
        {
            return Result.Failure<OwnershipDto>(vehicle is null ? VehicleErrors.NotFound : VehicleErrors.OwnershipNotFound);
        }

        if (reviewer.UserId == ownership.RequestedByUserId || reviewer.IsOrBelongsTo(ownership.Owner)
            || (vehicle.VerifiedOwnership is { } current && reviewer.IsOrBelongsTo(current.Owner)))
        {
            return Result.Failure<OwnershipDto>(VehicleErrors.SelfVerification);
        }

        var now = clock.UtcNow;
        if (reason is null)
        {
            vehicle.VerifyOwnership(ownershipId, reviewer.UserId, now);
        }
        else
        {
            vehicle.RejectOwnership(ownershipId, reviewer.UserId, reason, now);
        }

        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, reviewer.UserId, reason is null ? VehicleAuditAction.OwnershipVerified : VehicleAuditAction.OwnershipRejected, now, ownershipId));
        return await SaveAsync(vehicle.Id, reviewer.UserId, "ownership", reason is null, () => OwnershipDto.From(ownership), cancellationToken);
    }

    private async Task<Result<AgreementDto>> ReviewAgreementAsync(Guid vehicleId, Guid agreementId, string? reason, CancellationToken cancellationToken)
    {
        var (vehicle, reviewer) = await LoadAsync(vehicleId, cancellationToken);
        if (vehicle?.FindAgreementOrNull(agreementId) is not { } agreement)
        {
            return Result.Failure<AgreementDto>(vehicle is null ? VehicleErrors.NotFound : VehicleErrors.AgreementNotFound);
        }

        if (!AgreementReview.CanReview(agreement, reviewer))
        {
            return Result.Failure<AgreementDto>(VehicleErrors.SelfVerification);
        }

        var now = clock.UtcNow;
        if (reason is null)
        {
            vehicle.VerifyOperatingAgreement(agreementId, reviewer.UserId, now);
        }
        else
        {
            vehicle.RejectOperatingAgreement(agreementId, reviewer.UserId, reason, now);
        }

        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, reviewer.UserId, reason is null ? VehicleAuditAction.AgreementVerified : VehicleAuditAction.AgreementRejected, now, agreementId));
        return await SaveAsync(vehicle.Id, reviewer.UserId, "operating agreement", reason is null, () => AgreementDto.From(agreement, Text.UtcDate(now), AgreementTermination.CanTerminate(agreement, vehicle.ManagingParty, vehicle.IsDecommissioned, reviewer, Text.UtcDate(now))), cancellationToken);
    }

    private async Task<Result<InspectionDto>> ReviewInspectionAsync(Guid vehicleId, Guid inspectionId, string? reason, CancellationToken cancellationToken)
    {
        var (vehicle, reviewer) = await LoadAsync(vehicleId, cancellationToken);
        if (vehicle?.FindInspectionOrNull(inspectionId) is not { } inspection)
        {
            return Result.Failure<InspectionDto>(vehicle is null ? VehicleErrors.NotFound : VehicleErrors.InspectionNotFound);
        }

        if (reviewer.UserId == inspection.RecordedByUserId || reviewer.IsOrBelongsTo(vehicle.ManagingParty))
        {
            return Result.Failure<InspectionDto>(VehicleErrors.SelfVerification);
        }

        var now = clock.UtcNow;
        if (reason is null)
        {
            vehicle.ApproveInspection(inspectionId, reviewer.UserId, now);

            // Same transaction: obsolete reminders are suppressed and the new current inspection gets its reminder.
            await InspectionReminderScheduler.RescheduleAsync(reminders, vehicle, now, cancellationToken);
        }
        else
        {
            vehicle.RejectInspection(inspectionId, reviewer.UserId, reason, now);
        }

        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, reviewer.UserId, reason is null ? VehicleAuditAction.InspectionApproved : VehicleAuditAction.InspectionRejected, now, inspectionId));
        return await SaveAsync(vehicle.Id, reviewer.UserId, "inspection", reason is null, () => InspectionDto.From(inspection, now), cancellationToken);
    }

    private async Task<(Vehicle? Vehicle, VehicleCaller Reviewer)> LoadAsync(Guid vehicleId, CancellationToken cancellationToken) =>
        (await vehicles.GetAggregateAsync(vehicleId, cancellationToken), await callers.ResolveAsync(cancellationToken));

    private async Task<Result<T>> SaveAsync<T>(Guid vehicleId, Guid reviewerId, string kind, bool approved, Func<T> result, CancellationToken cancellationToken)
    {
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
        {
            return Result.Failure<T>(error);
        }

        LogReviewed(kind, vehicleId, approved ? "approved" : "rejected", reviewerId);
        return Result.Success(result());
    }

    private static Error? RequireReason(string? reason) =>
        Text.CollapseWhitespace(reason) is { Length: <= 500 } ? null : VehicleErrors.ReasonRequired;

    [LoggerMessage(Level = LogLevel.Information, Message = "Vehicle {Kind} of vehicle {VehicleId} {Outcome} by platform operator {ReviewerId}")]
    private partial void LogReviewed(string kind, Guid vehicleId, string outcome, Guid reviewerId);
}
