using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Drivers.Application.Abstractions;
using Drivers.Application.Access;
using Drivers.Application.Assignments;
using Drivers.Application.Common;
using Drivers.Application.Licenses;
using Drivers.Application.Profiles;
using Drivers.Application.Reminders;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;
using Drivers.Domain.Drivers;
using Drivers.Domain.Licenses;
using Identity.Contracts;
using Microsoft.Extensions.Logging;

namespace Drivers.Application.Verification;

/// <summary>
/// Platform-operator review (the API restricts these endpoints to <c>PLATFORM_ADMIN</c>). A reviewer cannot review their
/// own licence nor a driver affiliated with an organization the reviewer belongs to. Verifying a licence supersedes the
/// driver's earlier verified record of the same class and reschedules expiry reminders. Suspending a driver ends their
/// assignments. The review covers the submitted data and document references only: no files are stored yet.
/// </summary>
public sealed class DriverVerificationHandler(
    DriverCallerResolver callers,
    IDriverRepository drivers,
    IDriverReadStore readStore,
    IAssignmentRepository assignments,
    IConcurrencyLockRepository locks,
    ILicenseClassCatalog licenseClasses,
    ILicenseReminderRepository reminders,
    IUserDirectory users,
    IDriverAuditLog auditLog,
    IDriversUnitOfWork unitOfWork,
    IDateTimeProvider clock,
    ILogger<DriverVerificationHandler> logger)
{
    private const string SuspendedReason = "The driver was suspended by the platform.";

    public async Task<Result<PagedResult<PendingLicenseDto>>> ListPendingLicensesAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<PendingLicenseDto>>(paging.Error);
        }

        var rows = await readStore.ListPendingLicensesAsync(paging.Value, cancellationToken);
        var classes = await ClassesByIdAsync(cancellationToken);
        var names = await users.GetFullNamesAsync(rows.Items.Select(r => r.DriverUserId).Distinct().ToList(), cancellationToken);
        var today = Text.UtcDate(clock.UtcNow);
        return Result.Success(rows.Map(r => new PendingLicenseDto(
            r.DriverCode, r.DriverUserId, names.GetValueOrDefault(r.DriverUserId), DriverLicenseDto.From(r.License, classes[r.License.LicenseClassId], showFullNumber: true, today))));
    }

    public Task<Result<DriverLicenseDto>> VerifyLicenseAsync(Guid driverId, Guid licenseId, CancellationToken cancellationToken) =>
        ReviewLicenseAsync(driverId, licenseId, DriverAuditAction.LicenseVerified, (driver, reviewer, now) => driver.VerifyLicense(licenseId, reviewer, now), cancellationToken);

    public Task<Result<DriverLicenseDto>> RejectLicenseAsync(Guid driverId, Guid licenseId, string? reason, CancellationToken cancellationToken) =>
        ReviewLicenseAsync(driverId, licenseId, DriverAuditAction.LicenseRejected, (driver, reviewer, now) => driver.RejectLicense(licenseId, reviewer, reason, now), cancellationToken);

    public async Task<Result<DriverDto>> SuspendDriverAsync(Guid driverId, string? reason, CancellationToken cancellationToken)
    {
        var loaded = await LoadForReviewAsync(driverId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverDto>(loaded.Error);
        }

        var (driver, reviewer, now) = loaded.Value;
        driver.Suspend(reason, now);
        await AssignmentLocks.EndForDriverAsync(assignments, locks, auditLog, driver.Id, _ => true, SuspendedReason, reviewer, now, cancellationToken);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, reviewer, DriverAuditAction.StatusChanged, now, details: EnumCode.ToCode(driver.Status)));
        return await SaveDriverAsync(driver, reviewer, cancellationToken);
    }

    public async Task<Result<DriverDto>> ReinstateDriverAsync(Guid driverId, CancellationToken cancellationToken)
    {
        var loaded = await LoadForReviewAsync(driverId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverDto>(loaded.Error);
        }

        var (driver, reviewer, now) = loaded.Value;
        driver.Reinstate(now);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, reviewer, DriverAuditAction.StatusChanged, now, details: EnumCode.ToCode(driver.Status)));
        return await SaveDriverAsync(driver, reviewer, cancellationToken);
    }

    private async Task<Result<DriverLicenseDto>> ReviewLicenseAsync(
        Guid driverId, Guid licenseId, DriverAuditAction action, Func<Driver, Guid, DateTimeOffset, DriverLicense> review, CancellationToken cancellationToken)
    {
        var loaded = await LoadForReviewAsync(driverId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverLicenseDto>(loaded.Error);
        }

        var (driver, reviewer, now) = loaded.Value;
        if (driver.FindLicenseOrNull(licenseId) is not { } target)
        {
            return Result.Failure<DriverLicenseDto>(DriverErrors.LicenseNotFound);
        }

        // Approving re-checks licence-number ownership under the number's lock: another driver may have been verified for
        // the same number since this record was submitted, or concurrently with this request.
        if (action == DriverAuditAction.LicenseVerified
            && await LicenseNumberOwnership.CheckBeforeVerifyAsync(locks, drivers, target, now, cancellationToken) is { } conflict)
        {
            return Result.Failure<DriverLicenseDto>(conflict);
        }

        var license = review(driver, reviewer, now);
        await LicenseReminderScheduler.RescheduleAsync(reminders, driver, now, cancellationToken);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, reviewer, action, now, license.Id, EnumCode.ToCode(license.Status)));
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
        {
            return Result.Failure<DriverLicenseDto>(error);
        }

        logger.LogInformation("Licence {LicenseId} of driver {DriverId} reviewed by {ReviewerId}: {Status}", license.Id, driver.Id, reviewer, EnumCode.ToCode(license.Status));
        var classes = await ClassesByIdAsync(cancellationToken);
        return Result.Success(DriverLicenseDto.From(license, classes[license.LicenseClassId], showFullNumber: true, Text.UtcDate(now)));
    }

    /// <summary>Loads the driver and applies the conflict-of-interest rule.</summary>
    private async Task<Result<(Driver Driver, Guid Reviewer, DateTimeOffset Now)>> LoadForReviewAsync(Guid driverId, CancellationToken cancellationToken)
    {
        var driver = await drivers.GetAggregateAsync(driverId, cancellationToken);
        if (driver is null)
        {
            return Result.Failure<(Driver, Guid, DateTimeOffset)>(DriverErrors.NotFound);
        }

        var caller = await callers.ResolveAsync(cancellationToken);
        if (DriverAccess.Evaluate(driver, caller).IsRelated)
        {
            return Result.Failure<(Driver, Guid, DateTimeOffset)>(DriverErrors.PlatformConflictOfInterest);
        }

        return Result.Success((driver, caller.UserId, clock.UtcNow));
    }

    private async Task<Result<DriverDto>> SaveDriverAsync(Driver driver, Guid reviewer, CancellationToken cancellationToken)
    {
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
        {
            return Result.Failure<DriverDto>(error);
        }

        logger.LogInformation("Driver {DriverId} status changed to {Status} by {ReviewerId}", driver.Id, EnumCode.ToCode(driver.Status), reviewer);
        var names = await users.GetFullNamesAsync([driver.UserId], cancellationToken);
        return Result.Success(DriverDto.From(driver, names.GetValueOrDefault(driver.UserId), isSelf: false));
    }

    private async Task<IReadOnlyDictionary<Guid, Domain.LicenseClasses.LicenseClass>> ClassesByIdAsync(CancellationToken cancellationToken) =>
        (await licenseClasses.GetAllAsync(cancellationToken)).ToDictionary(c => c.Id);
}
