namespace Vehicles.Domain.Eligibility;

/// <summary>The outcome with every reason found (the check does not stop at the first one, so all missing requirements are listed).</summary>
public sealed record EligibilityAssessment(EligibilityOutcome Outcome, IReadOnlyList<EligibilityReason> Reasons);
