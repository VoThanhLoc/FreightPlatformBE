namespace Drivers.Contracts;

/// <param name="Code">Stable reason code, for example <c>LICENSE_EXPIRED</c> or <c>LICENSE_CLASS_INSUFFICIENT</c>.</param>
/// <param name="Severity"><c>BLOCKING</c> (makes the driver ineligible) or <c>REVIEW</c> (needs review).</param>
public sealed record DriverEligibilityReasonInfo(string Code, string Severity, string Message);
