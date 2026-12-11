namespace Drivers.Domain.Eligibility;

/// <summary>Organizations: the organization's status and whether the driver is still an active member with the DRIVER role there.</summary>
public sealed record OrganizationFacts(Guid OrganizationId, bool OrganizationActive, bool DriverMembershipActive);
