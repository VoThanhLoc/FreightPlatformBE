namespace Drivers.Application.Affiliations;

/// <param name="DriverUserId">The member's user id (as listed by the organization's members), not a driver id.</param>
public sealed record CreateAffiliationCommand(Guid OrganizationId, Guid DriverUserId, string? AffiliationType, DateOnly? StartDate);
