namespace Drivers.Application.Assignments;

/// <param name="AssignAs"><c>USER</c> (the caller, as the vehicle's owner or operator) or <c>ORGANIZATION</c>.</param>
/// <param name="OrganizationId">Required with <c>ORGANIZATION</c>: one of the caller's organizations.</param>
public sealed record CreateAssignmentCommand(
    Guid DriverId,
    Guid VehicleId,
    string? AssignAs,
    Guid? OrganizationId,
    string? AssignmentType,
    DateOnly? StartDate,
    DateOnly? EndDate);
