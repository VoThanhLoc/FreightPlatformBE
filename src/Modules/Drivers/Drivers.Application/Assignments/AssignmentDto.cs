using Drivers.Domain.Assignments;
using Drivers.Domain.Common;

namespace Drivers.Application.Assignments;

/// <summary>
/// A driver-to-vehicle assignment. <see cref="Status"/> is as of today (an active assignment past its end date reads
/// <c>ENDED</c>). <see cref="AssignedByPartyType"/>/<see cref="AssignedByPartyId"/>: the vehicle's owner or operator that
/// assigned the driver.
/// </summary>
public sealed record AssignmentDto(
    Guid Id,
    Guid DriverId,
    Guid VehicleId,
    string AssignedByPartyType,
    Guid AssignedByPartyId,
    string AssignmentType,
    DateOnly StartDate,
    DateOnly? EndDate,
    string Status,
    string? EndReason,
    DateTimeOffset? EndedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static AssignmentDto From(DriverVehicleAssignment assignment, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        return new AssignmentDto(
            assignment.Id, assignment.DriverId, assignment.VehicleId, EnumCode.ToCode(assignment.AssignedByPartyType), assignment.AssignedByPartyId,
            EnumCode.ToCode(assignment.AssignmentType), assignment.StartDate, assignment.EndDate, EnumCode.ToCode(assignment.StatusOn(today)), assignment.EndReason,
            assignment.EndedAt, assignment.CreatedAt, assignment.UpdatedAt);
    }
}
