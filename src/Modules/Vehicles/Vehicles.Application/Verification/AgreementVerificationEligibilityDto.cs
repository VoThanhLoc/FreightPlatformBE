using Vehicles.Domain.Agreements;

namespace Vehicles.Application.Verification;

/// <summary>
/// Whether an operating agreement could be verified at <paramref name="EvaluatedAt"/>, judged on the agreement and its vehicle
/// only: not on who asks (that is <see cref="AgreementReviewDto.CanReview"/>). A hint that can go stale: verify re-checks
/// everything and stays the authority.
/// </summary>
/// <param name="CanVerify">True when there are no blockers.</param>
/// <param name="Blockers">What verify would refuse the agreement for, in verify's order: the first is the error verify would return.</param>
/// <param name="EvaluatedAt">The UTC instant the agreement was evaluated at.</param>
public sealed record AgreementVerificationEligibilityDto(bool CanVerify, IReadOnlyList<AgreementVerificationBlockerDto> Blockers, DateTimeOffset EvaluatedAt)
{
    public static AgreementVerificationEligibilityDto From(IReadOnlyList<AgreementVerificationBlocker> blockers, DateTimeOffset evaluatedAt) =>
        new(blockers.Count == 0, [.. blockers.Select(b => new AgreementVerificationBlockerDto(b.Code, b.Message))], evaluatedAt);
}
