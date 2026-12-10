using BuildingBlocks.Application.Results;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Access;
using Vehicles.Application.Common;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;
using Vehicles.Domain.Documents;
using Vehicles.Domain.Inspections;

namespace Vehicles.Application.Inspections;

/// <summary>
/// Inspection history. The managing party (VEHICLES.VEHICLE.MANAGE) records and submits inspections; the managing party
/// and operators read them (VEHICLES.VEHICLE.READ). Approval is a platform operation.
/// </summary>
public sealed class InspectionHandler(
    VehicleContextLoader loader,
    IVehicleDocumentRepository documents,
    IVehicleAuditLog auditLog,
    IVehiclesUnitOfWork unitOfWork)
{
    private static readonly VehicleDocumentType[] CertificateTypes = [VehicleDocumentType.InspectionCertificate];

    public async Task<Result<InspectionDto>> RecordAsync(RecordInspectionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!EnumCode.TryParse<InspectionStatus>(command.Status, out var status))
        {
            return Result.Failure<InspectionDto>(VehicleErrors.InspectionStatusInvalid);
        }

        var loaded = await loader.ForManagerChangeAsync(command.VehicleId, VehiclePermissions.VehicleManage, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<InspectionDto>(loaded.Error);
        }

        var (vehicle, caller, _, now) = loaded.Value;
        if (!InspectionDetails.TryCreate(command.InspectionNumber, command.InspectionCenter, command.InspectedAt, status, command.ValidFrom, command.ExpiresAt, now, out var details, out var failure))
        {
            return Result.Failure<InspectionDto>(VehicleErrors.Validation(failure));
        }

        if (await VehicleInput.CheckDocumentAsync(documents, vehicle.Id, command.DocumentId, CertificateTypes, cancellationToken) is { } documentError)
        {
            return Result.Failure<InspectionDto>(documentError);
        }

        var inspection = vehicle.RecordInspection(details, command.DocumentId, caller.UserId, now);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.InspectionRecorded, now, inspection.Id, inspection.InspectionNumber));
        return await SaveAsync(inspection, now, cancellationToken);
    }

    public async Task<Result<InspectionDto>> SubmitAsync(Guid vehicleId, Guid inspectionId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForManagerChangeAsync(vehicleId, VehiclePermissions.VehicleManage, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<InspectionDto>(loaded.Error);
        }

        var (vehicle, caller, _, now) = loaded.Value;
        if (vehicle.FindInspectionOrNull(inspectionId) is null)
        {
            return Result.Failure<InspectionDto>(VehicleErrors.InspectionNotFound);
        }

        var inspection = vehicle.SubmitInspection(inspectionId, now);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.InspectionSubmitted, now, inspection.Id));
        return await SaveAsync(inspection, now, cancellationToken);
    }

    /// <summary>Inspection history, newest inspection first.</summary>
    public async Task<Result<PagedResult<InspectionDto>>> ListAsync(Guid vehicleId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<InspectionDto>>(paging.Error);
        }

        var loaded = await loader.ForReadAsync(vehicleId, VehiclePermissions.VehicleRead, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<PagedResult<InspectionDto>>(loaded.Error);
        }

        var now = loaded.Value.Now;
        return Result.Success(loaded.Value.Vehicle.Inspections
            .OrderByDescending(i => i.InspectedAt).ThenByDescending(i => i.CreatedAt)
            .Select(i => InspectionDto.From(i, now))
            .ToList()
            .ToPaged(paging.Value));
    }

    public async Task<Result<CurrentInspectionDto>> GetCurrentAsync(Guid vehicleId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForReadAsync(vehicleId, VehiclePermissions.VehicleRead, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<CurrentInspectionDto>(loaded.Error);
        }

        var now = loaded.Value.Now;
        if (loaded.Value.Vehicle.CurrentInspection is not { } current)
        {
            return Result.Failure<CurrentInspectionDto>(VehicleErrors.NoApprovedInspection);
        }

        var valid = current.IsValidAt(now);
        int? days = valid ? Math.Max(0, (int)Math.Ceiling((current.ExpiresAt!.Value - now).TotalDays)) : null;
        return Result.Success(new CurrentInspectionDto(InspectionDto.From(current, now), valid, days));
    }

    private async Task<Result<InspectionDto>> SaveAsync(VehicleInspection inspection, DateTimeOffset now, CancellationToken cancellationToken) =>
        SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<InspectionDto>(error)
            : Result.Success(InspectionDto.From(inspection, now));
}
