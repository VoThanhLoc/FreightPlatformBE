using Vehicles.Application.Agreements;

namespace Vehicles.Application.Verification;

/// <summary>A record waiting for a platform operator's review, with the vehicle it belongs to.</summary>
public sealed record PendingVerificationDto<T>(Guid VehicleId, string VehicleCode, string LicensePlate, T Item);

/// <summary>
/// An operating agreement for platform review (queue entry or review detail), with the vehicle it belongs to. Queue
/// entries are pending; the review detail returns the agreement in its current status.
/// </summary>
/// <param name="CanReview">
/// Whether the <b>current reviewer</b> may verify or reject this agreement (<see cref="Access.AgreementReview.CanReview"/>):
/// false when they created it or are, or belong to, one of its parties. Independent of status: offer the actions only when
/// <c>Item.Status</c> is <c>PENDING_VERIFICATION</c> as well. Informational only: verify and reject re-check everything.
/// </param>
public sealed record AgreementReviewDto(Guid VehicleId, string VehicleCode, string LicensePlate, AgreementDto Item, bool CanReview);
