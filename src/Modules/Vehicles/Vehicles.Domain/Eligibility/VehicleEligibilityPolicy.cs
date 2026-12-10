using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.MasterData;
using Vehicles.Domain.Vehicles;
using static Vehicles.Domain.Eligibility.EligibilityReasonCodes;

namespace Vehicles.Domain.Eligibility;

/// <summary>
/// Whether a vehicle may be used for a job. A pure function of the vehicle aggregate, its master data, the requirements
/// and the time, so every rule is unit tested. <see cref="VehicleStatus.Active"/> alone never makes a vehicle eligible:
/// verified ownership, an operating agreement in effect granted by that owner, and a currently valid approved inspection
/// are all required. Driver eligibility (licences) and shipment matching are not part of this check.
/// </summary>
public static class VehicleEligibilityPolicy
{
    public static EligibilityAssessment Evaluate(Vehicle vehicle, VehicleType vehicleType, VehicleBodyType? bodyType, EligibilityRequirements requirements, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        ArgumentNullException.ThrowIfNull(vehicleType);
        ArgumentNullException.ThrowIfNull(requirements);

        var reasons = new List<EligibilityReason>();
        void Block(string code, string message) => reasons.Add(new(code, EligibilityReasonSeverity.Blocking, message));
        void Review(string code, string message) => reasons.Add(new(code, EligibilityReasonSeverity.Review, message));

        if (vehicle.Status != VehicleStatus.Active)
        {
            Block(VehicleNotActive, "The vehicle is not active.");
        }

        if (!vehicleType.IsActive)
        {
            Review(VehicleTypeInactive, "The vehicle's type is no longer offered; review its classification.");
        }

        if (bodyType is { IsActive: false })
        {
            Review(BodyTypeInactive, "The vehicle's body type is no longer offered; review its classification.");
        }

        CheckOwnership(vehicle, Block, Review);
        CheckAgreements(vehicle, requirements.Operator, Text.UtcDate(now), Block, Review);
        CheckInspection(vehicle, now, Block, Review);
        CheckSpecification(vehicle, vehicleType, bodyType, requirements, Block, Review);

        var outcome = reasons.Any(r => r.Severity == EligibilityReasonSeverity.Blocking) ? EligibilityOutcome.Ineligible
            : reasons.Count > 0 ? EligibilityOutcome.NeedsReview
            : EligibilityOutcome.Eligible;
        return new EligibilityAssessment(outcome, reasons);
    }

    private static void CheckOwnership(Vehicle vehicle, Action<string, string> block, Action<string, string> review)
    {
        if (vehicle.VerifiedOwnership is not null)
        {
            return;
        }

        // A pending claim is not ownership: it blocks, and is reported in addition so the caller knows why.
        block(OwnershipNotVerified, "The vehicle has no verified owner.");
        if (vehicle.PendingOwnershipClaim is not null)
        {
            review(OwnershipPendingVerification, "The ownership claim is waiting for verification.");
        }
    }

    private static void CheckAgreements(Vehicle vehicle, PartyReference? requiredOperator, DateOnly today, Action<string, string> block, Action<string, string> review)
    {
        var owner = vehicle.VerifiedOwnership?.Owner;
        bool ForOperator(VehicleOperatingAgreement a) => requiredOperator is null || a.Operator == requiredOperator;

        var inEffect = vehicle.AgreementsInEffectOn(today);
        var valid = vehicle.AuthorizedAgreementsOn(today);
        if (valid.Any(ForOperator))
        {
            return;
        }

        // No agreement authorized by the current verified owner is in effect: always blocking. Agreements that are pending or
        // were granted by a previous owner do not authorize operation; they are reported in addition, for review.
        if (requiredOperator is not null && valid.Count > 0)
        {
            block(OperatorNotAuthorized, "The requested operator has no operating agreement in effect for this vehicle.");
        }
        else
        {
            block(NoActiveOperatingAgreement, "The vehicle has no verified operating agreement in effect today.");
        }

        if (inEffect.Any(a => a.Owner != owner && ForOperator(a)))
        {
            review(OperatingAgreementOwnerChanged, "An operating agreement was granted by a previous owner; the current owner must confirm or replace it.");
        }

        if (vehicle.OperatingAgreements.Any(a => a.Status == AgreementStatus.PendingVerification && (a.EndDate is null || a.EndDate >= today) && ForOperator(a)))
        {
            review(OperatingAgreementPendingVerification, "An operating agreement is waiting for verification.");
        }
    }

    private static void CheckInspection(Vehicle vehicle, DateTimeOffset now, Action<string, string> block, Action<string, string> review)
    {
        var current = vehicle.CurrentInspection;
        if (current?.IsValidAt(now) == true)
        {
            return;
        }

        // Without a currently valid approved inspection the vehicle is never eligible; a newer record awaiting verification
        // is reported in addition (it may restore eligibility once approved).
        if (current is null)
        {
            block(NoApprovedInspection, "The vehicle has no approved inspection.");
        }
        else if (current.Status == InspectionStatus.Failed)
        {
            block(InspectionFailed, "The latest approved inspection was failed.");
        }
        else if (now >= current.ExpiresAt)
        {
            block(InspectionExpired, "The latest approved inspection has expired.");
        }
        else
        {
            block(InspectionNotYetValid, "The latest approved inspection is not valid yet.");
        }

        if (vehicle.Inspections.Any(i => i.VerificationStatus == InspectionVerificationStatus.PendingVerification && (current is null || i.InspectedAt > current.InspectedAt)))
        {
            review(InspectionPendingVerification, "A newer inspection record is waiting for verification.");
        }
    }

    private static void CheckSpecification(Vehicle vehicle, VehicleType vehicleType, VehicleBodyType? bodyType, EligibilityRequirements requirements, Action<string, string> block, Action<string, string> review)
    {
        if (requirements.VehicleTypeCodes.Count > 0 && !requirements.VehicleTypeCodes.Contains(vehicleType.Code))
        {
            block(VehicleTypeNotAccepted, "The vehicle type is not one of the accepted types.");
        }

        if (requirements.BodyTypeCodes.Count > 0 && (bodyType is null || !requirements.BodyTypeCodes.Contains(bodyType.Code)))
        {
            block(BodyTypeNotAccepted, "The body type is not one of the accepted body types.");
        }

        if (requirements.MinPayloadCapacity is { } minPayload && vehicle.PayloadCapacity < minPayload)
        {
            block(PayloadCapacityInsufficient, "The payload capacity is below the required capacity.");
        }

        if (requirements.MaxGrossWeight is { } maxGross && vehicle.DesignGrossWeight + (vehicle.TrailerGrossWeight ?? 0) > maxGross)
        {
            block(GrossWeightExceedsLimit, "The gross combination weight exceeds the allowed limit.");
        }

        if (requirements.MinVolume is { } minVolume)
        {
            if (vehicle.Volume is not { } volume)
            {
                review(VolumeUnknown, "The vehicle's cargo volume is not recorded.");
            }
            else if (volume < minVolume)
            {
                block(VolumeInsufficient, "The cargo volume is below the required volume.");
            }
        }

        if (requirements.RequiresTrailer && !vehicle.HasTrailer)
        {
            block(TrailerRequired, "A vehicle with a trailer is required.");
        }

        if (vehicle.HasTrailer && requirements.TrailerTypes.Count > 0 && (vehicle.TrailerType is not { } trailerType || !requirements.TrailerTypes.Contains(trailerType)))
        {
            block(TrailerTypeNotAccepted, "The trailer type is not one of the accepted trailer types.");
        }

        if (requirements.RequiredSpecialVehicleType is { } special && vehicle.SpecialVehicleType != special)
        {
            block(SpecialVehicleTypeRequired, "The job requires a special vehicle type this vehicle does not have.");
        }
    }
}
