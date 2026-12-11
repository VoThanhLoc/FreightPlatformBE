using BuildingBlocks.Application.Results;
using Drivers.Application.Abstractions;
using Drivers.Application.Access;
using Drivers.Application.Common;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;
using Drivers.Domain.Documents;

namespace Drivers.Application.Documents;

/// <summary>
/// Driver document metadata. Only the driver registers their documents; the document starts <c>PENDING_UPLOAD</c> because
/// no file storage is integrated (no file is accepted and none is claimed to exist). The driver reads all their documents;
/// an organization with DRIVERS.DOCUMENT.READ reads only driving licences and health certificates. Identity cards and
/// other documents stay private. Anyone else gets 404.
/// </summary>
public sealed class DriverDocumentHandler(
    DriverContextLoader loader,
    IDriverDocumentRepository documents,
    IDriverAuditLog auditLog,
    IDriversUnitOfWork unitOfWork)
{
    private static readonly DriverDocumentType[] AllTypes = Enum.GetValues<DriverDocumentType>();
    private static readonly DriverDocumentType[] OrganizationTypes = AllTypes.Where(DriverDocument.IsVisibleToOrganizations).ToArray();

    public async Task<Result<DriverDocumentDto>> RegisterAsync(RegisterDriverDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await loader.ForSelfAsync(command.DriverId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverDocumentDto>(loaded.Error);
        }

        var (driver, caller, _, now) = loaded.Value;
        if (!EnumCode.TryParse<DriverDocumentType>(command.DocumentType, out var type))
        {
            return Result.Failure<DriverDocumentDto>(DriverErrors.DocumentTypeInvalid);
        }

        if (!DocumentFile.TryCreate(command.OriginalFileName, command.ContentType, command.FileSize, out var file, out var failure))
        {
            return Result.Failure<DriverDocumentDto>(DriverErrors.Validation(failure));
        }

        var document = DriverDocument.Register(driver.Id, type, file, command.IssuedAt, command.ExpiresAt, caller.UserId, now);
        documents.Add(document);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, caller.UserId, DriverAuditAction.DocumentRegistered, now, document.Id, EnumCode.ToCode(type)));
        return SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<DriverDocumentDto>(error)
            : Result.Success(DriverDocumentDto.From(document));
    }

    public async Task<Result<PagedResult<DriverDocumentDto>>> ListAsync(Guid driverId, string? type, string? status, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<DriverDocumentDto>>(paging.Error);
        }

        var typeFilter = CodeFilter.Parse<DriverDocumentType>(type, DriverErrors.DocumentTypeInvalid);
        if (typeFilter.IsFailure)
        {
            return Result.Failure<PagedResult<DriverDocumentDto>>(typeFilter.Error);
        }

        var statusFilter = CodeFilter.Parse<DriverDocumentStatus>(status, DriverErrors.DocumentStatusInvalid);
        if (statusFilter.IsFailure)
        {
            return Result.Failure<PagedResult<DriverDocumentDto>>(statusFilter.Error);
        }

        var visible = await VisibleTypesAsync(driverId, cancellationToken);
        if (visible.IsFailure)
        {
            return Result.Failure<PagedResult<DriverDocumentDto>>(visible.Error);
        }

        var types = visible.Value.Where(t => typeFilter.Value is null || t == typeFilter.Value).ToList();
        if (types.Count == 0)
        {
            return Result.Success(new PagedResult<DriverDocumentDto>([], paging.Value.Page, paging.Value.PageSize, 0));
        }

        var result = await documents.ListAsync(driverId, types, statusFilter.Value, paging.Value, cancellationToken);
        return Result.Success(result.Map(DriverDocumentDto.From));
    }

    public async Task<Result<DriverDocumentDto>> GetAsync(Guid driverId, Guid documentId, CancellationToken cancellationToken)
    {
        var visible = await VisibleTypesAsync(driverId, cancellationToken);
        if (visible.IsFailure)
        {
            return Result.Failure<DriverDocumentDto>(visible.Error);
        }

        var document = await documents.GetAsync(driverId, documentId, cancellationToken);
        return document is not null && visible.Value.Contains(document.DocumentType)
            ? Result.Success(DriverDocumentDto.From(document))
            : Result.Failure<DriverDocumentDto>(DriverErrors.DocumentNotFound);
    }

    private async Task<Result<IReadOnlyCollection<DriverDocumentType>>> VisibleTypesAsync(Guid driverId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForReadAsync(driverId, DriverPermissions.DocumentRead, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<IReadOnlyCollection<DriverDocumentType>>(loaded.Error);
        }

        return Result.Success<IReadOnlyCollection<DriverDocumentType>>(loaded.Value.Access.IsSelf ? AllTypes : OrganizationTypes);
    }
}
