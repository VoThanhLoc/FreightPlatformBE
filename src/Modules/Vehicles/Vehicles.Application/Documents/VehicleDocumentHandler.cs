using BuildingBlocks.Application.Results;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Access;
using Vehicles.Application.Common;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;
using Vehicles.Domain.Documents;

namespace Vehicles.Application.Documents;

/// <summary>
/// Vehicle document metadata. Registration needs VEHICLES.VEHICLE.MANAGE in the managing party; the document starts
/// <c>PENDING_UPLOAD</c> because no file storage is integrated (no file is accepted and none is claimed to exist).
/// Reading needs VEHICLES.DOCUMENT.READ: the managing party sees every document, an operator with an agreement in effect
/// only the road documents (<see cref="VehicleDocument.IsVisibleToOperators"/>). Anyone else, including shippers and
/// warehouse operators without a relation to the vehicle, gets 404.
/// </summary>
public sealed class VehicleDocumentHandler(
    VehicleContextLoader loader,
    IVehicleDocumentRepository documents,
    IVehicleAuditLog auditLog,
    IVehiclesUnitOfWork unitOfWork)
{
    private static readonly VehicleDocumentType[] OperatorVisibleTypes = Enum.GetValues<VehicleDocumentType>().Where(VehicleDocument.IsVisibleToOperators).ToArray();

    public async Task<Result<VehicleDocumentDto>> RegisterAsync(RegisterVehicleDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await loader.ForManagerChangeAsync(command.VehicleId, VehiclePermissions.VehicleManage, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<VehicleDocumentDto>(loaded.Error);
        }

        var (vehicle, caller, _, now) = loaded.Value;
        if (vehicle.IsDecommissioned)
        {
            return Result.Failure<VehicleDocumentDto>(Error.Failure("Vehicle.Decommissioned", "The vehicle is decommissioned and cannot be changed."));
        }

        if (!EnumCode.TryParse<VehicleDocumentType>(command.DocumentType, out var type))
        {
            return Result.Failure<VehicleDocumentDto>(VehicleErrors.DocumentTypeInvalid);
        }

        if (!DocumentFile.TryCreate(command.OriginalFileName, command.ContentType, command.FileSize, out var file, out var failure))
        {
            return Result.Failure<VehicleDocumentDto>(VehicleErrors.Validation(failure));
        }

        var document = VehicleDocument.Register(vehicle.Id, type, file, command.IssuedAt, command.ExpiresAt, caller.UserId, now);
        documents.Add(document);
        auditLog.Add(VehicleAuditEntry.Record(vehicle.Id, caller.UserId, VehicleAuditAction.DocumentRegistered, now, document.Id, EnumCode.ToCode(type)));

        return SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<VehicleDocumentDto>(error)
            : Result.Success(VehicleDocumentDto.From(document));
    }

    public async Task<Result<PagedResult<VehicleDocumentDto>>> ListAsync(Guid vehicleId, string? type, string? status, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<VehicleDocumentDto>>(paging.Error);
        }

        VehicleDocumentType? typeFilter = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            if (!EnumCode.TryParse<VehicleDocumentType>(type, out var parsedType))
            {
                return Result.Failure<PagedResult<VehicleDocumentDto>>(VehicleErrors.DocumentTypeInvalid);
            }

            typeFilter = parsedType;
        }

        VehicleDocumentStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!EnumCode.TryParse<VehicleDocumentStatus>(status, out var parsedStatus))
            {
                return Result.Failure<PagedResult<VehicleDocumentDto>>(VehicleErrors.DocumentStatusInvalid);
            }

            statusFilter = parsedStatus;
        }

        var visible = await VisibleTypesAsync(vehicleId, cancellationToken);
        if (visible.IsFailure)
        {
            return Result.Failure<PagedResult<VehicleDocumentDto>>(visible.Error);
        }

        var types = visible.Value.Where(t => typeFilter is null || t == typeFilter).ToList();
        if (types.Count == 0)
        {
            return Result.Success(new PagedResult<VehicleDocumentDto>([], paging.Value.Page, paging.Value.PageSize, 0));
        }

        var result = await documents.ListAsync(vehicleId, types, statusFilter, paging.Value, cancellationToken);
        return Result.Success(result.Map(VehicleDocumentDto.From));
    }

    public async Task<Result<VehicleDocumentDto>> GetAsync(Guid vehicleId, Guid documentId, CancellationToken cancellationToken)
    {
        var visible = await VisibleTypesAsync(vehicleId, cancellationToken);
        if (visible.IsFailure)
        {
            return Result.Failure<VehicleDocumentDto>(visible.Error);
        }

        var document = await documents.GetAsync(vehicleId, documentId, cancellationToken);
        return document is not null && visible.Value.Contains(document.DocumentType)
            ? Result.Success(VehicleDocumentDto.From(document))
            : Result.Failure<VehicleDocumentDto>(VehicleErrors.DocumentNotFound);
    }

    private async Task<Result<IReadOnlyCollection<VehicleDocumentType>>> VisibleTypesAsync(Guid vehicleId, CancellationToken cancellationToken)
    {
        var loaded = await loader.LoadAsync(vehicleId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<IReadOnlyCollection<VehicleDocumentType>>(loaded.Error);
        }

        var access = loaded.Value.Access;
        if (access.ManagerCan(VehiclePermissions.DocumentRead))
        {
            return Result.Success<IReadOnlyCollection<VehicleDocumentType>>(Enum.GetValues<VehicleDocumentType>());
        }

        if (access.OperatorCan(VehiclePermissions.DocumentRead))
        {
            return Result.Success<IReadOnlyCollection<VehicleDocumentType>>(OperatorVisibleTypes);
        }

        return Result.Failure<IReadOnlyCollection<VehicleDocumentType>>(access.IsRelated ? VehicleErrors.Forbidden : VehicleErrors.NotFound);
    }
}
