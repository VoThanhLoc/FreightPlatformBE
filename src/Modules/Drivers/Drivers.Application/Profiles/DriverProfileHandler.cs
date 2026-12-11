using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Drivers.Application.Abstractions;
using Drivers.Application.Access;
using Drivers.Application.Assignments;
using Drivers.Application.Common;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;
using Drivers.Domain.Drivers;
using Identity.Contracts;
using Microsoft.Extensions.Logging;

namespace Drivers.Application.Profiles;

/// <summary>
/// The caller's own driver profile (<c>/api/drivers/me</c>) and the drivers the caller may see. A profile is created by the
/// account holder only, one per account; organizations never create drivers (they affiliate existing ones).
/// </summary>
public sealed class DriverProfileHandler(
    DriverContextLoader loader,
    DriverCallerResolver callers,
    IDriverRepository drivers,
    IDriverReadStore readStore,
    IAssignmentRepository assignments,
    IConcurrencyLockRepository locks,
    IUserDirectory users,
    IDriverAuditLog auditLog,
    IDriversUnitOfWork unitOfWork,
    IDateTimeProvider clock,
    ILogger<DriverProfileHandler> logger)
{
    private const string DeactivatedReason = "The driver stopped driving.";

    public async Task<Result<DriverDto>> RegisterMeAsync(DriverProfileCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var userId = callers.CurrentUserId;
        var account = await users.GetUserAsync(userId, cancellationToken);
        if (account is not { IsActive: true })
        {
            return Result.Failure<DriverDto>(DriverErrors.AccountNotActive);
        }

        if (await drivers.GetAggregateByUserAsync(userId, cancellationToken) is not null)
        {
            return Result.Failure<DriverDto>(DriverErrors.AlreadyRegistered);
        }

        var now = clock.UtcNow;
        var driver = Driver.Register(userId, command.ProfessionalSinceYear, command.HomeBase, now);
        drivers.Add(driver);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, userId, DriverAuditAction.DriverRegistered, now));
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken), DriverErrors.AlreadyRegistered) is { } error)
        {
            return Result.Failure<DriverDto>(error);
        }

        logger.LogInformation("Driver {DriverId} registered by user {UserId}", driver.Id, userId);
        return Result.Success(DriverDto.From(driver, account.FullName, isSelf: true));
    }

    public async Task<Result<DriverDto>> GetMeAsync(CancellationToken cancellationToken)
    {
        var loaded = await loader.ForMeAsync(cancellationToken);
        return loaded.IsFailure ? Result.Failure<DriverDto>(loaded.Error) : Result.Success(await ToDtoAsync(loaded.Value.Driver, true, cancellationToken));
    }

    public async Task<Result<DriverDto>> UpdateMeAsync(DriverProfileCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await loader.ForMeAsync(cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverDto>(loaded.Error);
        }

        var (driver, caller, _, now) = loaded.Value;
        driver.UpdateProfile(command.ProfessionalSinceYear, command.HomeBase, now);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, caller.UserId, DriverAuditAction.ProfileUpdated, now));
        return await SaveAsync(driver, cancellationToken);
    }

    /// <summary>The driver stops driving: their active and future assignments end.</summary>
    public async Task<Result<DriverDto>> DeactivateMeAsync(CancellationToken cancellationToken)
    {
        var loaded = await loader.ForMeAsync(cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverDto>(loaded.Error);
        }

        var (driver, caller, _, now) = loaded.Value;
        driver.Deactivate(now);
        await AssignmentLocks.EndForDriverAsync(assignments, locks, auditLog, driver.Id, _ => true, DeactivatedReason, caller.UserId, now, cancellationToken);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, caller.UserId, DriverAuditAction.StatusChanged, now, details: EnumCode.ToCode(driver.Status)));
        return await SaveAsync(driver, cancellationToken);
    }

    public async Task<Result<DriverDto>> ReactivateMeAsync(CancellationToken cancellationToken)
    {
        var loaded = await loader.ForMeAsync(cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<DriverDto>(loaded.Error);
        }

        var (driver, caller, _, now) = loaded.Value;
        driver.Reactivate(now);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, caller.UserId, DriverAuditAction.StatusChanged, now, details: EnumCode.ToCode(driver.Status)));
        return await SaveAsync(driver, cancellationToken);
    }

    public async Task<Result<DriverDto>> GetAsync(Guid driverId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForReadAsync(driverId, DriverPermissions.DriverRead, cancellationToken);
        return loaded.IsFailure
            ? Result.Failure<DriverDto>(loaded.Error)
            : Result.Success(await ToDtoAsync(loaded.Value.Driver, loaded.Value.Access.IsSelf, cancellationToken));
    }

    /// <summary>The caller's own profile and the drivers affiliated with organizations where the caller may read drivers.</summary>
    public async Task<Result<PagedResult<DriverDto>>> ListAsync(Guid? organizationId, string? status, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<DriverDto>>(paging.Error);
        }

        var statusFilter = CodeFilter.Parse<DriverStatus>(status, DriverErrors.StatusInvalid);
        if (statusFilter.IsFailure)
        {
            return Result.Failure<PagedResult<DriverDto>>(statusFilter.Error);
        }

        var caller = await callers.ResolveAsync(cancellationToken);
        if (organizationId is { } orgId && caller.RequireOrganizationRead(orgId, DriverPermissions.DriverRead) is { IsFailure: true } denied)
        {
            return Result.Failure<PagedResult<DriverDto>>(denied.Error);
        }

        var filter = new DriverListFilter(caller.UserId, caller.OrganizationsWith(DriverPermissions.DriverRead), organizationId, statusFilter.Value);
        var result = await readStore.ListDriversAsync(filter, paging.Value, cancellationToken);
        var names = await users.GetFullNamesAsync(result.Items.Select(d => d.UserId).ToList(), cancellationToken);
        return Result.Success(result.Map(d => DriverDto.From(d, names.GetValueOrDefault(d.UserId), d.UserId == caller.UserId)));
    }

    private async Task<Result<DriverDto>> SaveAsync(Driver driver, CancellationToken cancellationToken) =>
        SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<DriverDto>(error)
            : Result.Success(await ToDtoAsync(driver, true, cancellationToken));

    private async Task<DriverDto> ToDtoAsync(Driver driver, bool isSelf, CancellationToken cancellationToken)
    {
        var names = await users.GetFullNamesAsync([driver.UserId], cancellationToken);
        return DriverDto.From(driver, names.GetValueOrDefault(driver.UserId), isSelf);
    }
}
