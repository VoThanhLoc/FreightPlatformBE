using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.Domain.Eligibility;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.Vehicles;
using static Vehicles.Domain.Eligibility.EligibilityReasonCodes;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Domain;

public sealed class EligibilityTests
{
    private static EligibilityAssessment Evaluate(Vehicle vehicle, EligibilityRequirements? requirements = null, DateTimeOffset? at = null) =>
        VehicleEligibilityPolicy.Evaluate(vehicle, Truck, Box, requirements ?? EligibilityRequirements.None, at ?? Now);

    private static IReadOnlyList<string> Codes(EligibilityAssessment assessment) => assessment.Reasons.Select(r => r.Code).ToList();

    [Fact]
    public void A_verified_vehicle_with_an_agreement_and_a_valid_inspection_is_eligible()
    {
        var assessment = Evaluate(Eligible());
        Assert.Equal(EligibilityOutcome.Eligible, assessment.Outcome);
        Assert.Empty(assessment.Reasons);
    }

    [Fact]
    public void An_active_status_alone_is_not_enough()
    {
        var assessment = Evaluate(Registered());
        Assert.Equal(EligibilityOutcome.Ineligible, assessment.Outcome);
        Assert.Equal([OwnershipNotVerified, OwnershipPendingVerification, NoActiveOperatingAgreement, NoApprovedInspection], Codes(assessment));
    }

    [Fact]
    public void A_rejected_ownership_without_a_pending_claim_blocks()
    {
        var vehicle = Registered();
        vehicle.RejectOwnership(vehicle.PendingOwnershipClaim!.Id, PlatformOperator, "No proof.", Now);
        Assert.Contains(OwnershipNotVerified, Codes(Evaluate(vehicle)));
    }

    [Fact]
    public void Inactive_vehicles_are_ineligible()
    {
        var vehicle = Eligible();
        vehicle.ChangeStatus(VehicleStatus.Inactive, OwnerUser, Now);
        var assessment = Evaluate(vehicle);
        Assert.Equal(EligibilityOutcome.Ineligible, assessment.Outcome);
        Assert.Equal([VehicleNotActive], Codes(assessment));
    }

    [Fact]
    public void Expired_failed_and_pending_inspections()
    {
        var vehicle = Eligible();
        var expiry = vehicle.CurrentInspection!.ExpiresAt!.Value;
        Assert.Equal([InspectionExpired], Codes(Evaluate(vehicle, at: expiry)));

        var renewal = vehicle.RecordInspection(Inspection("KD-RENEW", Now.AddDays(-1)), null, OwnerUser, Now);
        vehicle.SubmitInspection(renewal.Id, Now);
        var pending = Evaluate(vehicle, at: expiry);
        Assert.Equal(EligibilityOutcome.Ineligible, pending.Outcome);
        Assert.Equal([InspectionExpired, InspectionPendingVerification], Codes(pending));

        var failedVehicle = Eligible();
        ApprovedInspection(failedVehicle, Inspection("KD-FAIL", Now.AddDays(-1), InspectionStatus.Failed));
        Assert.Equal([InspectionFailed], Codes(Evaluate(failedVehicle)));

        var futureVehicle = Owned();
        ApprovedInspection(futureVehicle, Inspection("KD-FUTURE", Now.AddDays(-1), validFrom: Now.AddDays(5), expiresAt: Now.AddMonths(6)));
        Assert.Contains(InspectionNotYetValid, Codes(Evaluate(futureVehicle)));
    }

    [Fact]
    public void The_requested_operator_must_hold_an_agreement_in_effect()
    {
        var vehicle = Eligible();
        Assert.Equal(EligibilityOutcome.Eligible, Evaluate(vehicle, new EligibilityRequirements { Operator = PartyReference.User(Operator) }).Outcome);

        var other = Evaluate(vehicle, new EligibilityRequirements { Operator = PartyReference.Organization(Guid.CreateVersion7()) });
        Assert.Equal([OperatorNotAuthorized], Codes(other));
    }

    [Fact]
    public void Agreements_pending_or_granted_by_a_previous_owner_do_not_authorize_operation()
    {
        var vehicle = Owned();
        ApprovedInspection(vehicle, Inspection());
        var agreement = vehicle.CreateOperatingAgreement(PartyReference.User(Operator), AgreementType.Lease, Today, null, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        Assert.Equal([NoActiveOperatingAgreement, OperatingAgreementPendingVerification], Codes(Evaluate(vehicle)));

        vehicle.VerifyOperatingAgreement(agreement.Id, PlatformOperator, Now);
        var transfer = vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now);
        vehicle.VerifyOwnership(transfer.Id, PlatformOperator, Now);

        var assessment = Evaluate(vehicle);
        Assert.Equal(EligibilityOutcome.Ineligible, assessment.Outcome);
        Assert.Equal([NoActiveOperatingAgreement, OperatingAgreementOwnerChanged], Codes(assessment));
    }

    [Fact]
    public void An_expired_agreement_is_not_in_effect()
    {
        var vehicle = Owned();
        ApprovedInspection(vehicle, Inspection());
        var agreement = vehicle.CreateOperatingAgreement(PartyReference.User(Operator), AgreementType.Lease, Today, Today.AddDays(3), null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        vehicle.VerifyOperatingAgreement(agreement.Id, PlatformOperator, Now);

        Assert.Equal([NoActiveOperatingAgreement], Codes(Evaluate(vehicle, at: Now.AddDays(4))));
    }

    [Fact]
    public void Specification_requirements_list_every_missing_requirement()
    {
        var vehicle = Eligible(Spec(gross: 15_000m, payload: 8_000m, volume: null));
        var requirements = new EligibilityRequirements
        {
            VehicleTypeCodes = new HashSet<string>(["TRACTOR"]),
            BodyTypeCodes = new HashSet<string>(["FLATBED"]),
            MinPayloadCapacity = 9_000m,
            MaxGrossWeight = 14_000m,
            MinVolume = 30m,
            RequiresTrailer = true,
            RequiredSpecialVehicleType = SpecialVehicleType.HazardousGoods,
        };

        var assessment = Evaluate(vehicle, requirements);

        Assert.Equal(EligibilityOutcome.Ineligible, assessment.Outcome);
        Assert.Equal(
            [VehicleTypeNotAccepted, BodyTypeNotAccepted, PayloadCapacityInsufficient, GrossWeightExceedsLimit, VolumeUnknown, TrailerRequired, SpecialVehicleTypeRequired],
            Codes(assessment));
        Assert.Equal(EligibilityReasonSeverity.Review, assessment.Reasons.Single(r => r.Code == VolumeUnknown).Severity);
    }

    [Fact]
    public void Trailer_weight_counts_toward_the_gross_limit_and_trailer_types_are_checked()
    {
        var vehicle = Eligible(Spec(gross: 15_000m, hasTrailer: true, trailerType: TrailerType.FullTrailer, trailerGross: 10_000m));

        Assert.Equal([GrossWeightExceedsLimit], Codes(Evaluate(vehicle, new EligibilityRequirements { MaxGrossWeight = 20_000m })));
        Assert.Equal([TrailerTypeNotAccepted], Codes(Evaluate(vehicle, new EligibilityRequirements { TrailerTypes = new HashSet<TrailerType>([TrailerType.SemiTrailer]) })));
        Assert.Equal(EligibilityOutcome.Eligible, Evaluate(vehicle, new EligibilityRequirements { MaxGrossWeight = 25_000m, RequiresTrailer = true }).Outcome);
    }

    [Fact]
    public void Unknown_volume_alone_needs_review()
    {
        var vehicle = Eligible(Spec(volume: null));
        var assessment = Evaluate(vehicle, new EligibilityRequirements { MinVolume = 10m });
        Assert.Equal(EligibilityOutcome.NeedsReview, assessment.Outcome);
    }
}
