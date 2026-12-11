using BuildingBlocks.Application.Results;
using Drivers.Application.Abstractions;
using Drivers.Application.Access;
using Drivers.Application.Common;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Licenses;

namespace Drivers.Application.Licenses;

/// <summary>
/// A driver's licence records. Only the driver records, submits and withdraws their own licences (organizations cannot
/// claim licences for a driver); only a platform operator verifies them (<c>DriverVerificationHandler</c>). Reading needs
/// DRIVERS.LICENSE.READ in an organization the driver is affiliated with, which shows the number masked. Licence-number
/// ownership across drivers: <see cref="LicenseNumberOwnership"/> (drafts reserve nothing; submitting checks it).
/// </summary>
public sealed class LicenseHandler(
    DriverContextLoader loader,
    IDriverRepository drivers,
    ILicenseClassCatalog licenseClasses,
    IDriverDocumentRepository documents,
    IConcurrencyLockRepository locks,
    IDriverAuditLog auditLog,
    IDriversUnitOfWork unitOfWork)
{
    public async Task<Result<DriverLicenseDto>> AddAsync(AddLicenseCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await loader.ForSelfAsync(command.DriverId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverLicenseDto>(loaded.Error);
        }

        var (driver, caller, _, now) = loaded.Value;
        var classes = await licenseClasses.GetAllAsync(cancellationToken);
        var licenseClass = classes.SingleOrDefault(c => string.Equals(c.Code, command.LicenseClass?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (licenseClass is null)
        {
            return Result.Failure<DriverLicenseDto>(DriverErrors.LicenseClassUnknown);
        }

        if (!LicenseNumber.TryNormalize(command.LicenseNumber, out var number, out var failure))
        {
            return Result.Failure<DriverLicenseDto>(DriverErrors.Validation(failure));
        }

        if (command.DocumentId is { } documentId && await documents.GetAsync(driver.Id, documentId, cancellationToken) is not { CanSupportLicense: true })
        {
            return Result.Failure<DriverLicenseDto>(DriverErrors.DocumentNotUsable);
        }

        var license = driver.AddLicense(licenseClass, number, command.IssuedOn, command.ExpiresOn, command.IssuingAuthority, command.DocumentId, now);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, caller.UserId, DriverAuditAction.LicenseRecorded, now, license.Id, licenseClass.Code));
        return SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<DriverLicenseDto>(error)
            : Result.Success(DriverLicenseDto.From(license, licenseClass, showFullNumber: true, loaded.Value.Today));
    }

    /// <summary>Submits a draft for verification, unless another driver has the number pending or verified (409 <c>License.NumberInUse</c>).</summary>
    public Task<Result<DriverLicenseDto>> SubmitAsync(Guid driverId, Guid licenseId, CancellationToken cancellationToken) =>
        ChangeAsync(
            driverId, licenseId, DriverAuditAction.LicenseSubmitted, (context, license) => context.Driver.SubmitLicense(license.Id, context.Now), cancellationToken,
            (context, license) => LicenseNumberOwnership.CheckBeforeSubmitAsync(locks, drivers, license, context.Now, cancellationToken));

    public Task<Result<DriverLicenseDto>> WithdrawAsync(Guid driverId, Guid licenseId, CancellationToken cancellationToken) =>
        ChangeAsync(driverId, licenseId, DriverAuditAction.LicenseWithdrawn, (context, license) => context.Driver.WithdrawLicense(license.Id, context.Now), cancellationToken);

    public async Task<Result<PagedResult<DriverLicenseDto>>> ListAsync(Guid driverId, string? status, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<DriverLicenseDto>>(paging.Error);
        }

        var statusFilter = CodeFilter.Parse<LicenseStatus>(status, DriverErrors.LicenseStatusInvalid);
        if (statusFilter.IsFailure)
        {
            return Result.Failure<PagedResult<DriverLicenseDto>>(statusFilter.Error);
        }

        var loaded = await loader.ForReadAsync(driverId, DriverPermissions.LicenseRead, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<PagedResult<DriverLicenseDto>>(loaded.Error);
        }

        var classes = await ClassesByIdAsync(cancellationToken);
        var context = loaded.Value;
        var records = context.Driver.Licenses
            .Where(l => statusFilter.Value is null || l.Status == statusFilter.Value)
            .OrderByDescending(l => l.IssuedOn).ThenByDescending(l => l.CreatedAt)
            .Select(l => DriverLicenseDto.From(l, classes[l.LicenseClassId], context.Access.IsSelf, context.Today))
            .ToList();
        return Result.Success(records.ToPaged(paging.Value));
    }

    public async Task<Result<DriverLicenseDto>> GetAsync(Guid driverId, Guid licenseId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForReadAsync(driverId, DriverPermissions.LicenseRead, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverLicenseDto>(loaded.Error);
        }

        var context = loaded.Value;
        var license = context.Driver.FindLicenseOrNull(licenseId);
        return license is null
            ? Result.Failure<DriverLicenseDto>(DriverErrors.LicenseNotFound)
            : Result.Success(DriverLicenseDto.From(license, (await ClassesByIdAsync(cancellationToken))[license.LicenseClassId], context.Access.IsSelf, context.Today));
    }

    public async Task<IReadOnlyList<LicenseClassDto>> ListClassesAsync(CancellationToken cancellationToken) =>
        (await licenseClasses.GetAllAsync(cancellationToken)).Select(LicenseClassDto.From).ToList();

    private async Task<Result<DriverLicenseDto>> ChangeAsync(
        Guid driverId, Guid licenseId, DriverAuditAction action, Action<DriverContext, DriverLicense> change, CancellationToken cancellationToken,
        Func<DriverContext, DriverLicense, Task<Error?>>? precondition = null)
    {
        var loaded = await loader.ForSelfAsync(driverId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverLicenseDto>(loaded.Error);
        }

        var context = loaded.Value;
        var license = context.Driver.FindLicenseOrNull(licenseId);
        if (license is null)
        {
            return Result.Failure<DriverLicenseDto>(DriverErrors.LicenseNotFound);
        }

        if (precondition is not null && await precondition(context, license) is { } refused)
        {
            return Result.Failure<DriverLicenseDto>(refused);
        }

        change(context, license);
        auditLog.Add(DriverAuditEntry.Record(context.Driver.Id, context.Caller.UserId, action, context.Now, license.Id, EnumCode.ToCode(license.Status)));
        return SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<DriverLicenseDto>(error)
            : Result.Success(DriverLicenseDto.From(license, (await ClassesByIdAsync(cancellationToken))[license.LicenseClassId], showFullNumber: true, context.Today));
    }

    private async Task<IReadOnlyDictionary<Guid, LicenseClass>> ClassesByIdAsync(CancellationToken cancellationToken) =>
        (await licenseClasses.GetAllAsync(cancellationToken)).ToDictionary(c => c.Id);
}
