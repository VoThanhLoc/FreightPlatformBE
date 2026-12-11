using BuildingBlocks.Domain;
using Drivers.Domain.Common;

namespace Drivers.Domain.Assignments;

/// <summary>
/// A driver assigned to drive a vehicle over a period, by the party entitled to operate it (the vehicle's verified owner
/// or an operator holding an agreement the owner granted, as published by the Vehicles module). Assignments are never
/// deleted: ending one keeps it as history. Conflict rules (<see cref="Assign"/>):
/// <list type="bullet">
/// <item>A driver has at most one assignment in effect at any time (one vehicle at a time).</item>
/// <item>A vehicle has at most one <c>PRIMARY</c> driver at any time; <c>CO_DRIVER</c>s (long-haul teams) are unlimited.</item>
/// </list>
/// Concurrency: callers serialize assignments of the same driver and of the same vehicle through
/// <see cref="ConcurrencyLock"/> rows, so two concurrent requests cannot both pass the conflict check.
/// </summary>
public sealed class DriverVehicleAssignment : AggregateRoot<Guid>
{
    public const int EndReasonMaxLength = 500;

    // Also used by EF Core when materializing.
    private DriverVehicleAssignment(Guid id, Guid driverId, Guid vehicleId, PartyType assignedByPartyType, Guid assignedByPartyId, AssignmentType assignmentType, DateOnly startDate, DateOnly? endDate, Guid createdByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        DriverId = driverId;
        VehicleId = vehicleId;
        AssignedByPartyType = assignedByPartyType;
        AssignedByPartyId = assignedByPartyId;
        AssignmentType = assignmentType;
        StartDate = startDate;
        EndDate = endDate;
        CreatedByUserId = createdByUserId;
        Status = AssignmentStatus.Active;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid DriverId { get; private set; }

    /// <summary>A vehicle of the Vehicles module (by id; no foreign key across modules).</summary>
    public Guid VehicleId { get; private set; }

    /// <summary>The party that made the assignment: the vehicle's owner or operator (user or organization).</summary>
    public PartyType AssignedByPartyType { get; private set; }

    public Guid AssignedByPartyId { get; private set; }

    public AssignmentType AssignmentType { get; private set; }

    public DateOnly StartDate { get; private set; }

    /// <summary>Planned or actual last day; null while open-ended.</summary>
    public DateOnly? EndDate { get; private set; }

    public AssignmentStatus Status { get; private set; }

    public string? EndReason { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public Guid? EndedByUserId { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>The status as of <paramref name="today"/>: an active assignment past its end date reads as <c>ENDED</c>.</summary>
    public AssignmentStatus StatusOn(DateOnly today) =>
        Status == AssignmentStatus.Active && EndDate is { } end && end < today ? AssignmentStatus.Ended : Status;

    public bool IsInEffectOn(DateOnly today) => Status == AssignmentStatus.Active && StartDate <= today && (EndDate is null || today <= EndDate);

    /// <summary>Whether both are active and their periods share at least one day.</summary>
    public bool Overlaps(DriverVehicleAssignment other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Status == AssignmentStatus.Active && other.Status == AssignmentStatus.Active
            && StartDate <= (other.EndDate ?? DateOnly.MaxValue)
            && other.StartDate <= (EndDate ?? DateOnly.MaxValue);
    }

    /// <summary>
    /// Creates an assignment after checking the conflict rules against every other assignment of the driver and of the
    /// vehicle (both lists must be complete and current: load them under the assignment locks).
    /// </summary>
    public static DriverVehicleAssignment Assign(
        Guid driverId, Guid vehicleId, PartyType assignedByPartyType, Guid assignedByPartyId, AssignmentType assignmentType, DateOnly startDate, DateOnly? endDate,
        Guid createdByUserId, DateTimeOffset now, IReadOnlyCollection<DriverVehicleAssignment> driverAssignments, IReadOnlyCollection<DriverVehicleAssignment> vehicleAssignments)
    {
        ArgumentNullException.ThrowIfNull(driverAssignments);
        ArgumentNullException.ThrowIfNull(vehicleAssignments);
        if (!Enum.IsDefined(assignmentType) || !Enum.IsDefined(assignedByPartyType))
        {
            throw new DomainException("Assignment.TypeInvalid", "The assignment type must be PRIMARY or CO_DRIVER.");
        }

        if (startDate < Text.UtcDate(now))
        {
            throw new DomainException("Assignment.StartInPast", "An assignment cannot start in the past.");
        }

        if (endDate is { } end && end < startDate)
        {
            throw new DomainException("Assignment.DatesInvalid", "The end date must be on or after the start date.");
        }

        var assignment = new DriverVehicleAssignment(
            Guid.CreateVersion7(), driverId, vehicleId, assignedByPartyType, assignedByPartyId, assignmentType, startDate, endDate, createdByUserId, now);
        if (driverAssignments.Any(other => other.DriverId == driverId && assignment.Overlaps(other)))
        {
            throw new DomainException("Assignment.DriverAlreadyAssigned", "The driver is already assigned to a vehicle for an overlapping period.");
        }

        if (assignmentType == AssignmentType.Primary
            && vehicleAssignments.Any(other => other.VehicleId == vehicleId && other.AssignmentType == AssignmentType.Primary && assignment.Overlaps(other)))
        {
            throw new DomainException("Assignment.VehicleHasPrimaryDriver", "The vehicle already has a primary driver for an overlapping period.");
        }

        return assignment;
    }

    /// <summary>
    /// Ends the assignment today, or cancels it when it has not started yet. Returns false (and changes nothing) when it
    /// already ended.
    /// </summary>
    public bool End(string? reason, Guid actorUserId, DateTimeOffset now)
    {
        var today = Text.UtcDate(now);
        if (StatusOn(today) != AssignmentStatus.Active)
        {
            return false;
        }

        if (!Text.TryOptional(reason, EndReasonMaxLength, out var normalized))
        {
            throw new DomainException("Assignment.ReasonInvalid", $"The reason must be at most {EndReasonMaxLength} characters.");
        }

        if (StartDate > today)
        {
            Status = AssignmentStatus.Cancelled;
        }
        else
        {
            Status = AssignmentStatus.Ended;
            EndDate = today;
        }

        EndReason = normalized;
        EndedByUserId = actorUserId;
        EndedAt = now;
        UpdatedAt = now;
        return true;
    }
}
