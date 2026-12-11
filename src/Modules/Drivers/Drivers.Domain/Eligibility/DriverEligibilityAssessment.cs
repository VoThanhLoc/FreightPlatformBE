namespace Drivers.Domain.Eligibility;

/// <summary>The outcome and every reason found (empty when eligible).</summary>
public sealed record DriverEligibilityAssessment(DriverEligibilityOutcome Outcome, IReadOnlyList<DriverEligibilityReason> Reasons);
