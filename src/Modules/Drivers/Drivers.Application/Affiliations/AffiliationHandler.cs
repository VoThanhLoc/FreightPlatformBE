using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Drivers.Application.Abstractions;
using Drivers.Application.Access;
using Drivers.Application.Assignments;
using Drivers.Application.Common;
using Drivers.Domain.Affiliations;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;
using Drivers.Domain.Drivers;
using Identity.Contracts;
using Organizations.Contracts;

namespace Drivers.Application.Affiliations;

/// <summary>
/// Driver affiliations with transport organizations.
/// <list type="bullet">
/// <item>Created by OWNER/ADMIN (DRIVERS.AFFILIATION.MANAGE) of an active organization, only for a user who has a driver
/// profile and is an active member of that organization with the DRIVER role: membership comes from the user accepting the
/// organization's invitation, which is the driver's consent. Nothing else reveals whether a user has a driver profile.</item>
/// <item>Suspended, reactivated and terminated by the organization; terminated (resigned) by the driver.</item>
/// <item>Terminating ends the driver's active assignments made by that organization.</item>
/// </list>
/// The organization id always selects one of the caller's own memberships; another organization's affiliations are 404.
/// </summary>
public sealed class AffiliationHandler(
    DriverCallerResolver callers,
    DriverContextLoader loader,
    IDriverRepository drivers,
    IDriverReadStore readStore,
    IAssignmentRepository assignments,
    IConcurrencyLockRepository locks,
    IOrganizationDirectory organizations,
    IUserDirectory users,
    IDriverAuditLog auditLog,
    IDriversUnitOfWork unitOfWork,
    IDateTimeProvider clock)
{
    public async Task<Result<AffiliationDto>> CreateAsync(CreateAffiliationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var caller = await callers.ResolveAsync(cancellationToken);
        var grant = caller.RequireOrganizationChange(command.OrganizationId, DriverPermissions.AffiliationManage);
        if (grant.IsFailure)
        {
            return Result.Failure<AffiliationDto>(grant.Error);
        }

        if (!EnumCode.TryParse<AffiliationType>(command.AffiliationType, out var type))
        {
            return Result.Failure<AffiliationDto>(DriverErrors.AffiliationTypeInvalid);
        }

        // Consent and existence are one check, with one error: the user must be a DRIVER member here and have a profile.
        var memberships = await organizations.ListActiveMembershipsAsync(command.DriverUserId, cancellationToken);
        var isDriverMember = memberships.Any(m => m.OrganizationId == command.OrganizationId && m.RoleCodes.Contains(OrganizationRoleCodes.Driver));
        var driver = isDriverMember ? await drivers.GetAggregateByUserAsync(command.DriverUserId, cancellationToken) : null;
        if (driver is null)
        {
            return Result.Failure<AffiliationDto>(DriverErrors.AffiliationRequiresDriverMember);
        }

        var now = clock.UtcNow;
        var affiliation = driver.Affiliate(command.OrganizationId, type, command.StartDate ?? Text.UtcDate(now), caller.UserId, now);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, caller.UserId, DriverAuditAction.AffiliationCreated, now, affiliation.Id, EnumCode.ToCode(type)));
        return await SaveAsync(driver, affiliation, cancellationToken);
    }

    public async Task<Result<PagedResult<AffiliationDto>>> ListForOrganizationAsync(Guid organizationId, string? status, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<AffiliationDto>>(paging.Error);
        }

        var statusFilter = CodeFilter.Parse<AffiliationStatus>(status, DriverErrors.AffiliationStatusInvalid);
        if (statusFilter.IsFailure)
        {
            return Result.Failure<PagedResult<AffiliationDto>>(statusFilter.Error);
        }

        var caller = await callers.ResolveAsync(cancellationToken);
        var grant = caller.RequireOrganizationRead(organizationId, DriverPermissions.AffiliationRead);
        if (grant.IsFailure)
        {
            return Result.Failure<PagedResult<AffiliationDto>>(grant.Error);
        }

        var rows = await readStore.ListAffiliationsAsync(organizationId, statusFilter.Value, paging.Value, cancellationToken);
        var names = await users.GetFullNamesAsync(rows.Items.Select(r => r.DriverUserId).Distinct().ToList(), cancellationToken);
        return Result.Success(rows.Map(r => AffiliationDto.From(r.Affiliation, r.DriverCode, r.DriverUserId, names.GetValueOrDefault(r.DriverUserId))));
    }

    public async Task<Result<AffiliationDto>> GetForOrganizationAsync(Guid organizationId, Guid affiliationId, CancellationToken cancellationToken)
    {
        var caller = await callers.ResolveAsync(cancellationToken);
        var grant = caller.RequireOrganizationRead(organizationId, DriverPermissions.AffiliationRead);
        if (grant.IsFailure)
        {
            return Result.Failure<AffiliationDto>(grant.Error);
        }

        var driver = await drivers.GetAggregateByAffiliationAsync(affiliationId, cancellationToken);
        var affiliation = driver?.FindAffiliationOrNull(affiliationId);
        return driver is null || affiliation is null || affiliation.OrganizationId != organizationId
            ? Result.Failure<AffiliationDto>(DriverErrors.AffiliationNotFound)
            : Result.Success(await ToDtoAsync(driver, affiliation, cancellationToken));
    }

    public Task<Result<AffiliationDto>> SuspendAsync(Guid organizationId, Guid affiliationId, string? reason, CancellationToken cancellationToken) =>
        ChangeAsOrganizationAsync(organizationId, affiliationId, DriverAuditAction.AffiliationSuspended, (driver, affiliation, actor, now) =>
        {
            driver.SuspendAffiliation(affiliation.Id, reason, actor, now);
            return Task.CompletedTask;
        }, cancellationToken);

    public Task<Result<AffiliationDto>> ReactivateAsync(Guid organizationId, Guid affiliationId, CancellationToken cancellationToken) =>
        ChangeAsOrganizationAsync(organizationId, affiliationId, DriverAuditAction.AffiliationReactivated, (driver, affiliation, actor, now) =>
        {
            driver.ReactivateAffiliation(affiliation.Id, actor, now);
            return Task.CompletedTask;
        }, cancellationToken);

    public Task<Result<AffiliationDto>> TerminateAsync(Guid organizationId, Guid affiliationId, string? reason, CancellationToken cancellationToken) =>
        ChangeAsOrganizationAsync(organizationId, affiliationId, DriverAuditAction.AffiliationTerminated, (driver, affiliation, actor, now) =>
            TerminateAndEndAssignmentsAsync(driver, affiliation, reason, actor, now, cancellationToken), cancellationToken);

    /// <summary>The caller's own affiliations (all organizations, all statuses).</summary>
    public async Task<Result<IReadOnlyList<AffiliationDto>>> ListMineAsync(CancellationToken cancellationToken)
    {
        var loaded = await loader.ForMeAsync(cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<IReadOnlyList<AffiliationDto>>(loaded.Error);
        }

        var driver = loaded.Value.Driver;
        var name = (await users.GetFullNamesAsync([driver.UserId], cancellationToken)).GetValueOrDefault(driver.UserId);
        return Result.Success<IReadOnlyList<AffiliationDto>>(driver.Affiliations
            .OrderByDescending(a => a.StartDate).ThenByDescending(a => a.CreatedAt)
            .Select(a => AffiliationDto.From(a, driver.DriverCode, driver.UserId, name))
            .ToList());
    }

    /// <summary>The driver leaves an organization.</summary>
    public async Task<Result<AffiliationDto>> ResignAsync(Guid affiliationId, string? reason, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForMeAsync(cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<AffiliationDto>(loaded.Error);
        }

        var (driver, caller, _, now) = loaded.Value;
        var affiliation = driver.FindAffiliationOrNull(affiliationId);
        if (affiliation is null)
        {
            return Result.Failure<AffiliationDto>(DriverErrors.AffiliationNotFound);
        }

        await TerminateAndEndAssignmentsAsync(driver, affiliation, reason, caller.UserId, now, cancellationToken);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, caller.UserId, DriverAuditAction.AffiliationTerminated, now, affiliation.Id, "RESIGNED"));
        return await SaveAsync(driver, affiliation, cancellationToken);
    }

    private async Task<Result<AffiliationDto>> ChangeAsOrganizationAsync(
        Guid organizationId, Guid affiliationId, DriverAuditAction action, Func<Driver, DriverAffiliation, Guid, DateTimeOffset, Task> change, CancellationToken cancellationToken)
    {
        var caller = await callers.ResolveAsync(cancellationToken);
        var grant = caller.RequireOrganizationChange(organizationId, DriverPermissions.AffiliationManage);
        if (grant.IsFailure)
        {
            return Result.Failure<AffiliationDto>(grant.Error);
        }

        var driver = await drivers.GetAggregateByAffiliationAsync(affiliationId, cancellationToken);
        var affiliation = driver?.FindAffiliationOrNull(affiliationId);
        if (driver is null || affiliation is null || affiliation.OrganizationId != organizationId)
        {
            return Result.Failure<AffiliationDto>(DriverErrors.AffiliationNotFound);
        }

        var now = clock.UtcNow;
        await change(driver, affiliation, caller.UserId, now);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, caller.UserId, action, now, affiliation.Id, EnumCode.ToCode(affiliation.Status)));
        return await SaveAsync(driver, affiliation, cancellationToken);
    }

    private async Task TerminateAndEndAssignmentsAsync(Driver driver, DriverAffiliation affiliation, string? reason, Guid actorUserId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        driver.TerminateAffiliation(affiliation.Id, reason, actorUserId, now);
        await AssignmentLocks.EndForDriverAsync(
            assignments, locks, auditLog, driver.Id,
            a => a.AssignedByPartyType == PartyType.Organization && a.AssignedByPartyId == affiliation.OrganizationId,
            "The driver's affiliation with the assigning organization ended.", actorUserId, now, cancellationToken);
    }

    private async Task<Result<AffiliationDto>> SaveAsync(Driver driver, DriverAffiliation affiliation, CancellationToken cancellationToken) =>
        SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<AffiliationDto>(error)
            : Result.Success(await ToDtoAsync(driver, affiliation, cancellationToken));

    private async Task<AffiliationDto> ToDtoAsync(Driver driver, DriverAffiliation affiliation, CancellationToken cancellationToken)
    {
        var names = await users.GetFullNamesAsync([driver.UserId], cancellationToken);
        return AffiliationDto.From(affiliation, driver.DriverCode, driver.UserId, names.GetValueOrDefault(driver.UserId));
    }
}
