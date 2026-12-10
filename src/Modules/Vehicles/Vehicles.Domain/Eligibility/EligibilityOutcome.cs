namespace Vehicles.Domain.Eligibility;

/// <summary>Codes: <c>ELIGIBLE</c>, <c>INELIGIBLE</c>, <c>NEEDS_REVIEW</c>.</summary>
public enum EligibilityOutcome
{
    Eligible = 1,

    /// <summary>At least one blocking reason.</summary>
    Ineligible = 2,

    /// <summary>No blocking reason, but something waits for verification or cannot be determined from the data.</summary>
    NeedsReview = 3,
}

/// <summary>Codes: <c>BLOCKING</c>, <c>REVIEW</c>.</summary>
public enum EligibilityReasonSeverity
{
    Blocking = 1,
    Review = 2,
}
