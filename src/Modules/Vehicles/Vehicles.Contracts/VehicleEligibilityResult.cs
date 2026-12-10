namespace Vehicles.Contracts;

/// <param name="Outcome">One of <see cref="VehicleEligibilityOutcomes"/>.</param>
/// <param name="Reasons">Every reason found; empty when eligible.</param>
public sealed record VehicleEligibilityResult(Guid VehicleId, string Outcome, IReadOnlyList<VehicleEligibilityReason> Reasons, DateTimeOffset EvaluatedAt);

/// <param name="Code">Stable reason code, for example <c>INSPECTION_EXPIRED</c> or <c>PAYLOAD_CAPACITY_INSUFFICIENT</c>.</param>
/// <param name="Severity"><c>BLOCKING</c> (makes the vehicle ineligible) or <c>REVIEW</c> (needs review).</param>
public sealed record VehicleEligibilityReason(string Code, string Severity, string Message);

public static class VehicleEligibilityOutcomes
{
    public const string Eligible = "ELIGIBLE";
    public const string Ineligible = "INELIGIBLE";
    public const string NeedsReview = "NEEDS_REVIEW";
}
