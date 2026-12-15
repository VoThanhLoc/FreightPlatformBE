using Vehicles.Domain.Agreements;

namespace Vehicles.Application.Access;

/// <summary>
/// Who may review (verify or reject) an operating agreement, among the platform operators the host already restricts
/// review to. This is the single source of the rule, shared by the verify and reject use case and by
/// <c>AgreementReviewDto.CanReview</c>, so the flag can never disagree with what those endpoints allow on this point.
/// </summary>
public static class AgreementReview
{
    /// <summary>
    /// False when the reviewer created the agreement, or is (or is an active member of an organization that is) its owner
    /// or operator party. Verify and reject refuse such a reviewer with <c>Verification.SelfVerification</c>. It says
    /// nothing about the agreement's status or other domain rules, which verify and reject check afterwards.
    /// </summary>
    public static bool CanReview(VehicleOperatingAgreement agreement, VehicleCaller reviewer)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(reviewer);
        return reviewer.UserId != agreement.CreatedByUserId
            && !reviewer.IsOrBelongsTo(agreement.Owner)
            && !reviewer.IsOrBelongsTo(agreement.Operator);
    }
}
