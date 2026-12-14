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
    /// authorized party (and such a reviewer could not verify that agreement anyway).
    /// </summary>
    public async Task<Result<PagedResult<PendingVerificationDto<AgreementDto>>>> ListPendingAgreementsAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<PendingVerificationDto<AgreementDto>>>(paging.Error);
        }

        var today = Text.UtcDate(clock.UtcNow);
        var reviewer = await callers.ResolveAsync(cancellationToken);
        return Result.Success((await readStore.ListPendingAgreementsAsync(paging.Value, cancellationToken))
            .Map(p => new PendingVerificationDto<AgreementDto>(
                p.Agreement.VehicleId,
                p.VehicleCode,
                p.LicensePlate,
                AgreementDto.From(p.Agreement, today, AgreementTermination.CanTerminate(p.Agreement, p.ManagingParty, p.VehicleDecommissioned, reviewer, today)))));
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

        if (reviewer.UserId == agreement.CreatedByUserId || reviewer.IsOrBelongsTo(agreement.Owner) || reviewer.IsOrBelongsTo(agreement.Operator))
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
