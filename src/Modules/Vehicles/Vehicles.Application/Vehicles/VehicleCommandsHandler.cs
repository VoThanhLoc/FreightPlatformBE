using BuildingBlocks.Application.Results;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Access;
using Vehicles.Application.Common;
using Vehicles.Application.Reminders;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;
using Vehicles.Domain.Reminders;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Vehicles;

/// <summary>Changes to the vehicle record by its managing party.</summary>
public sealed class VehicleCommandsHandler(
    VehicleContextLoader loader,
    IVehicleMasterData masterData,
    IInspectionReminderRepository reminders,
    IVehicleAuditLog auditLog,
    IVehiclesUnitOfWork unitOfWork)
{
    /// <summary>Updates classification and technical data (VEHICLES.VEHICLE.MANAGE). The licence plate cannot change.</summary>
    public async Task<Result<VehicleDto>> UpdateAsync(UpdateVehicleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await loader.ForManagerChangeAsync(command.VehicleId, VehiclePermissions.VehicleManage, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<VehicleDto>(loaded.Error);
        }

        var (vehicle, caller, _, now) = loaded.Value;
        var parsed = await VehicleInput.ParseAsync(command.Specification, masterData, vehicle, now, cancellationToken);
        if (parsed.IsFailure)
        {
            return Result.Failure<VehicleDto>(parsed.Error);
        }

        vehicle.UpdateSpecification(parsed.Value.Classification, parsed.Value.Specification, now);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.VehicleUpdated, now, vehicle.Id));
        return await SaveAsync(loaded.Value, cancellationToken);
    }

    /// <summary>
    /// <c>ACTIVE ⇄ INACTIVE</c> needs VEHICLES.VEHICLE.MANAGE; <c>DECOMMISSIONED</c> (terminal; cancels a pending claim,
    /// terminates agreements and suppresses inspection reminders) needs VEHICLES.OWNERSHIP.MANAGE (OWNER, ADMIN).
    /// Besides the status change, each agreement the change terminated gets its own termination audit entry (agreements
    /// already expired are not terminated, so get none); all of it is saved in one transaction.
    /// </summary>
    public async Task<Result<VehicleDto>> ChangeStatusAsync(Guid vehicleId, string? status, CancellationToken cancellationToken)
    {
        if (!EnumCode.TryParse<VehicleStatus>(status, out var target))
        {
            return Result.Failure<VehicleDto>(VehicleErrors.StatusInvalid);
        }

        var permission = target == VehicleStatus.Decommissioned ? VehiclePermissions.OwnershipManage : VehiclePermissions.VehicleManage;
        var loaded = await loader.ForManagerChangeAsync(vehicleId, permission, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<VehicleDto>(loaded.Error);
        }

        var (vehicle, caller, _, now) = loaded.Value;
        var terminated = vehicle.ChangeStatus(target, caller.UserId, now);
        if (target == VehicleStatus.Decommissioned)
        {
            await InspectionReminderScheduler.SuppressAllAsync(reminders, vehicle.Id, ReminderSuppressionReason.VehicleDecommissioned, now, cancellationToken);
        }

        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.VehicleStatusChanged, now, vehicle.Id, EnumCode.ToCode(target)));
        foreach (var agreement in terminated)
        {
            auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.AgreementTerminated, now, agreement.Id, agreement.TerminationReason));
        }

        return await SaveAsync(loaded.Value, cancellationToken);
    }

    /// <summary>Saves, then re-evaluates the caller's access on the changed aggregate so the response reflects its new state.</summary>
    private async Task<Result<VehicleDto>> SaveAsync(VehicleContext context, CancellationToken cancellationToken)
    {
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
        {
            return Result.Failure<VehicleDto>(error);
        }

        var (types, bodies) = await masterData.GetAllAsync(cancellationToken);
        var access = VehicleAccess.Evaluate(context.Vehicle, context.Caller, context.Today);
        return Result.Success(VehicleDto.From(context.Vehicle, access, types, bodies));
    }
}
