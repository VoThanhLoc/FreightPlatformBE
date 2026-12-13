using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Microsoft.Extensions.Logging;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Access;
using Vehicles.Application.Common;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Vehicles;

/// <summary>
/// Registers a vehicle for the caller themself (<c>USER</c>) or for an active organization in which the caller holds
/// VEHICLES.OWNERSHIP.MANAGE (OWNER, ADMIN). The vehicle and the owner's ownership claim (pending verification) are
/// committed in one transaction; the claimant is derived from the access token and the caller's memberships, never
/// trusted from the request. Nobody becomes owner until a platform operator verifies the claim.
/// </summary>
public sealed partial class RegisterVehicleHandler(
    VehicleCallerResolver callers,
    IVehicleRepository vehicles,
    IVehicleMasterData masterData,
    IVehicleAuditLog auditLog,
    IVehiclesUnitOfWork unitOfWork,
    IDateTimeProvider clock,
    ILogger<RegisterVehicleHandler> logger)
{
    public async Task<Result<VehicleDto>> HandleAsync(RegisterVehicleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var caller = await callers.ResolveAsync(cancellationToken);

        var plate = LicensePlateFormat.Normalize(command.LicensePlate);
        if (plate is null)
        {
            return Result.Failure<VehicleDto>(VehicleErrors.LicensePlateInvalid);
        }

        if (!EnumCode.TryParse<PartyType>(command.OwnerType, out var ownerType)
            || (ownerType == PartyType.User) != (command.OwnerOrganizationId is null))
        {
            return Result.Failure<VehicleDto>(VehicleErrors.PartyTypeInvalid);
        }

        var claimant = ownerType == PartyType.User ? caller.Self : PartyReference.Organization(command.OwnerOrganizationId!.Value);
        if (caller.GrantFor(claimant) is not { IsActive: true } grant || !grant.Can(VehiclePermissions.OwnershipManage))
        {
            return Result.Failure<VehicleDto>(VehicleErrors.OwnerOrganizationNotAllowed);
        }

        var now = clock.UtcNow;
        var parsed = await VehicleInput.ParseAsync(command.Specification, masterData, null, now, cancellationToken);
        if (parsed.IsFailure)
        {
            return Result.Failure<VehicleDto>(parsed.Error);
        }

        if (await vehicles.LicensePlateInUseAsync(plate, cancellationToken))
        {
            return Result.Failure<VehicleDto>(VehicleErrors.LicensePlateInUse);
        }

        var vehicle = Vehicle.Register(plate, parsed.Value.Classification, parsed.Value.Specification, claimant, command.OwnershipStartDate, caller.UserId, now);
        vehicles.Add(vehicle);
        var claim = vehicle.PendingOwnershipClaim!;
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.VehicleRegistered, now, vehicle.Id, plate));
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.OwnershipClaimed, now, claim.Id, claimant.ToString()));

        // A concurrent registration of the same plate is caught by the filtered unique index.
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken), VehicleErrors.LicensePlateInUse) is { } error)
        {
            return Result.Failure<VehicleDto>(error);
        }

        LogRegistered(vehicle.Id, caller.UserId, EnumCode.ToCode(claimant.Type));
        var (types, bodies) = await masterData.GetAllAsync(cancellationToken);
        return Result.Success(VehicleDto.From(vehicle, VehicleAccess.Evaluate(vehicle, caller, Text.UtcDate(now)), types, bodies));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Vehicle {VehicleId} registered by user {UserId} for a {OwnerType} owner (claim pending verification)")]
    private partial void LogRegistered(Guid vehicleId, Guid userId, string ownerType);
}
