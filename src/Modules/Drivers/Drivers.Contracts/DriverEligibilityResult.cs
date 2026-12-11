namespace Drivers.Contracts;

/// <param name="Outcome">One of <see cref="DriverEligibilityOutcomes"/>.</param>
/// <param name="Reasons">Every reason found; empty when eligible.</param>
public sealed record DriverEligibilityResult(Guid DriverId, string Outcome, IReadOnlyList<DriverEligibilityReasonInfo> Reasons, DateTimeOffset EvaluatedAt);
