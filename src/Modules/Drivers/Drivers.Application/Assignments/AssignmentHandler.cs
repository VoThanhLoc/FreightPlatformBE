using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Drivers.Application.Abstractions;
using Drivers.Application.Access;
using Drivers.Application.Common;
using Drivers.Application.Eligibility;
using Drivers.Contracts;
using Drivers.Domain.Assignments;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;
using Drivers.Domain.Drivers;
using Vehicles.Contracts;

namespace Drivers.Application.Assignments;

/// <summary>
/// Driver-to-vehicle assignments.
/// <list type="bullet">
/// <item>The assigning party is the vehicle's verified owner or an operator under an agreement in effect (from
/// <see cref="IVehicleDirectory"/>), either an organization (the caller needs DRIVERS.ASSIGNMENT.MANAGE there and the driver
/// an open affiliation with it) or the caller as an individual, who can then only assign themself (an owner-driver).</item>
/// <item>The driver must not be ineligible for that vehicle and organization (licence class, verification, affiliation).</item>
/// <item>A driver has at most one assignment at a time; a vehicle at most one PRIMARY driver at a time and any number of
/// co-drivers. Checked under per-driver and per-vehicle lock rows (concurrent changes get 409) and backed by filtered unique
/// indexes on open-ended assignments.</item>
/// <item>Ended by the assigning party or the driver; history is kept.</item>
/// </list>
/// </summary>
public sealed class AssignmentHandler(
    DriverCallerResolver callers,
    IDriverRepository drivers,
    IAssignmentRepository assignments,
    IConcurrencyLockRepository locks,
    IDriverReadStore readStore,
    IVehicleDirectory vehicles,
    DriverEligibilityEvaluator evaluator,
    IDriverAuditLog auditLog,
    IDriversUnitOfWork unitOfWork,
    IDateTimeProvider clock)
{
    public async Task<Result<AssignmentDto>> CreateAsync(CreateAssignmentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!EnumCode.TryParse<AssignmentType>(command.AssignmentType, out var type))
        {
            return Result.Failure<AssignmentDto>(DriverErrors.AssignmentTypeInvalid);
        }

        var caller = await callers.ResolveAsync(cancellationToken);
        var party = ResolveAssigner(command, caller);
        if (party.IsFailure)
        {
            return Result.Failure<AssignmentDto>(party.Error);
        }

        // Locks first: everything the decision reads below (driver, affiliation, conflicting assignments) is read after
        // them, so a concurrent change that commits in between makes this commit fail instead of going unseen.
        var now = clock.UtcNow;
        await AssignmentLocks.LockDriverAndVehicleAsync(locks, command.DriverId, command.VehicleId, now, cancellationToken);
        var (partyType, partyId) = party.Value;
        var driver = await drivers.GetAggregateAsync(command.DriverId, cancellationToken);
        if (driver is null || !MayAssign(driver, partyType, partyId, caller))
        {
            return Result.Failure<AssignmentDto>(DriverErrors.NotFound);
        }

        var vehicle = await vehicles.GetVehicleFactsAsync(command.VehicleId, cancellationToken);
        var assigner = new VehicleParty(partyType == PartyType.User ? VehicleParties.User : VehicleParties.Organization, partyId);
        if (vehicle is null || (vehicle.VerifiedOwner != assigner && !vehicle.AuthorizedOperators.Contains(assigner)))
        {
            return Result.Failure<AssignmentDto>(DriverErrors.VehicleNotFound);
        }

        if (!vehicle.IsActive)
        {
            return Result.Failure<AssignmentDto>(DriverErrors.VehicleNotActive);
        }

        var eligibility = await evaluator.EvaluateAsync(driver, partyType == PartyType.Organization ? partyId : null, vehicle, now, cancellationToken);
        var blocking = eligibility.Reasons.Where(r => r.Severity == EnumCode.ToCode(Domain.Eligibility.DriverEligibilityReasonSeverity.Blocking)).Select(r => r.Code).ToList();
        if (eligibility.Outcome == DriverEligibilityOutcomes.Ineligible)
        {
            return Result.Failure<AssignmentDto>(DriverErrors.DriverNotEligible(blocking));
        }

        var assignment = DriverVehicleAssignment.Assign(
            driver.Id, vehicle.VehicleId, partyType, partyId, type, command.StartDate ?? Text.UtcDate(now), command.EndDate, caller.UserId, now,
            await assignments.ListActiveForDriverAsync(driver.Id, cancellationToken),
            await assignments.ListActiveForVehicleAsync(vehicle.VehicleId, cancellationToken));
        assignments.Add(assignment);
        auditLog.Add(DriverAuditEntry.Record(driver.Id, caller.UserId, DriverAuditAction.AssignmentCreated, now, assignment.Id, EnumCode.ToCode(type)));
        return SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error
            ? Result.Failure<AssignmentDto>(error)
            : Result.Success(AssignmentDto.From(assignment, Text.UtcDate(now)));
    }

    public async Task<Result<AssignmentDto>> GetAsync(Guid assignmentId, CancellationToken cancellationToken)
    {
        var assignment = await assignments.GetAsync(assignmentId, cancellationToken);
        if (assignment is null || !await CanReadAsync(assignment, cancellationToken))
        {
            return Result.Failure<AssignmentDto>(DriverErrors.AssignmentNotFound);
        }

        return Result.Success(AssignmentDto.From(assignment, Text.UtcDate(clock.UtcNow)));
    }

    public async Task<Result<PagedResult<AssignmentDto>>> ListAsync(
        Guid? driverId, Guid? vehicleId, Guid? organizationId, string? status, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<AssignmentDto>>(paging.Error);
        }

        var statusFilter = CodeFilter.Parse<AssignmentStatus>(status, DriverErrors.AssignmentStatusInvalid);
        if (statusFilter.IsFailure)
        {
            return Result.Failure<PagedResult<AssignmentDto>>(statusFilter.Error);
        }

        var caller = await callers.ResolveAsync(cancellationToken);
        if (organizationId is { } orgId && caller.RequireOrganizationRead(orgId, DriverPermissions.AssignmentRead) is { IsFailure: true } denied)
        {
            return Result.Failure<PagedResult<AssignmentDto>>(denied.Error);
        }

        var today = Text.UtcDate(clock.UtcNow);
        var filter = new AssignmentListFilter(caller.UserId, caller.OrganizationsWith(DriverPermissions.AssignmentRead), driverId, vehicleId, organizationId, statusFilter.Value, today);
        var result = await readStore.ListAssignmentsAsync(filter, paging.Value, cancellationToken);
        return Result.Success(result.Map(a => AssignmentDto.From(a, today)));
    }

    /// <summary>Ended by the assigning party (DRIVERS.ASSIGNMENT.MANAGE in the assigning organization, or the assigning user) or by the driver.</summary>
    public async Task<Result<AssignmentDto>> EndAsync(Guid assignmentId, string? reason, CancellationToken cancellationToken)
    {
        var assignment = await assignments.GetAsync(assignmentId, cancellationToken);
        if (assignment is null || !await CanReadAsync(assignment, cancellationToken))
        {
            return Result.Failure<AssignmentDto>(DriverErrors.AssignmentNotFound);
        }

        var caller = await callers.ResolveAsync(cancellationToken);
        var isDriver = await IsCallersDriverAsync(assignment.DriverId, caller, cancellationToken);
        var isAssigner = assignment.AssignedByPartyType == PartyType.User
            ? assignment.AssignedByPartyId == caller.UserId
            : caller.GrantFor(assignment.AssignedByPartyId)?.Can(DriverPermissions.AssignmentManage) == true;
        if (!isDriver && !isAssigner)
        {
            return Result.Failure<AssignmentDto>(DriverErrors.Forbidden);
        }

        var now = clock.UtcNow;
        if (assignment.End(reason, caller.UserId, now))
        {
            await AssignmentLocks.LockDriverAndVehicleAsync(locks, assignment.DriverId, assignment.VehicleId, now, cancellationToken);
            auditLog.Add(DriverAuditEntry.Record(assignment.DriverId, caller.UserId, DriverAuditAction.AssignmentEnded, now, assignment.Id, EnumCode.ToCode(assignment.Status)));
            if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
            {
                return Result.Failure<AssignmentDto>(error);
            }
        }

        return Result.Success(AssignmentDto.From(assignment, Text.UtcDate(now)));
    }

    /// <summary>The assigning party named in the request, checked against the caller's own grants.</summary>
    private static Result<(PartyType Type, Guid Id)> ResolveAssigner(CreateAssignmentCommand command, DriverCaller caller)
    {
        if (!EnumCode.TryParse<PartyType>(command.AssignAs, out var partyType))
        {
            return Result.Failure<(PartyType, Guid)>(DriverErrors.AssignerInvalid);
        }

        if (partyType == PartyType.User)
        {
            return command.OrganizationId is null
                ? Result.Success((PartyType.User, caller.UserId))
                : Result.Failure<(PartyType, Guid)>(DriverErrors.AssignerInvalid);
        }

        if (command.OrganizationId is not { } organizationId)
        {
            return Result.Failure<(PartyType, Guid)>(DriverErrors.AssignerInvalid);
        }

        var grant = caller.RequireOrganizationChange(organizationId, DriverPermissions.AssignmentManage);
        return grant.IsFailure ? Result.Failure<(PartyType, Guid)>(grant.Error) : Result.Success((PartyType.Organization, organizationId));
    }

    /// <summary>An organization assigns its affiliated drivers; an individual assigns only themself.</summary>
    private static bool MayAssign(Driver driver, PartyType partyType, Guid partyId, DriverCaller caller) =>
        partyType == PartyType.User ? driver.UserId == caller.UserId : driver.OpenAffiliationWith(partyId) is not null;

    private async Task<bool> CanReadAsync(DriverVehicleAssignment assignment, CancellationToken cancellationToken)
    {
        var caller = await callers.ResolveAsync(cancellationToken);
        return (assignment.AssignedByPartyType == PartyType.User && assignment.AssignedByPartyId == caller.UserId)
            || (assignment.AssignedByPartyType == PartyType.Organization && caller.GrantFor(assignment.AssignedByPartyId)?.Can(DriverPermissions.AssignmentRead) == true)
            || await IsCallersDriverAsync(assignment.DriverId, caller, cancellationToken);
    }

    private async Task<bool> IsCallersDriverAsync(Guid driverId, DriverCaller caller, CancellationToken cancellationToken) =>
        (await drivers.GetAggregateByUserAsync(caller.UserId, cancellationToken))?.Id == driverId;
}
