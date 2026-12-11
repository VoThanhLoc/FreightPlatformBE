namespace Drivers.Domain.Eligibility;

/// <summary>Codes <c>BLOCKING</c> (makes the driver ineligible) and <c>REVIEW</c> (needs a person to look).</summary>
public enum DriverEligibilityReasonSeverity
{
    Blocking = 1,
    Review = 2,
}
