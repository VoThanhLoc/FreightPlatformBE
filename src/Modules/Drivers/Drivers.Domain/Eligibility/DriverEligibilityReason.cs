namespace Drivers.Domain.Eligibility;

public sealed record DriverEligibilityReason(string Code, DriverEligibilityReasonSeverity Severity, string Message);
