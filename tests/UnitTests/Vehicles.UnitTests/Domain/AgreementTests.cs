using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Domain;

public sealed class AgreementTests
{
    private static readonly PartyReference Carrier = PartyReference.Organization(Guid.CreateVersion7());

    private static VehicleOperatingAgreement Activate(Vehicles.Domain.Vehicles.Vehicle vehicle, PartyReference operatorParty, AgreementType type, DateOnly start, DateOnly? end = null)
    {
        var agreement = vehicle.CreateOperatingAgreement(operatorParty, type, start, end, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        return vehicle.VerifyOperatingAgreement(agreement.Id, PlatformOperator, Now);
    }

    [Fact]
    public void Agreements_are_granted_only_by_a_verified_owner()
    {
        var vehicle = Registered();
        Fails(() => vehicle.CreateOperatingAgreement(Carrier, AgreementType.Lease, Today, null, null, OwnerUser, Now), "Agreement.OwnershipNotVerified");
    }

    [Fact]
    public void The_owner_is_taken_from_the_verified_ownership_and_drafts_need_verification()
    {
        var vehicle = Owned();
        var agreement = vehicle.CreateOperatingAgreement(Carrier, AgreementType.Lease, Today, Today.AddMonths(12), null, OwnerUser, Now);

        Assert.Equal(PartyReference.User(OwnerUser), agreement.Owner);
        Assert.Equal(AgreementStatus.Draft, agreement.Status);
        Assert.Null(agreement.VerifiedAt);
        Assert.False(agreement.IsInEffectOn(Today));

        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        Assert.Equal(AgreementStatus.PendingVerification, agreement.Status);
        vehicle.VerifyOperatingAgreement(agreement.Id, PlatformOperator, Now);

        Assert.Equal(AgreementStatus.Active, agreement.Status);
        Assert.Equal(PlatformOperator, agreement.VerifiedByUserId);
        Assert.True(agreement.IsInEffectOn(Today));
    }

    [Fact]
    public void Dates_and_parties_are_validated()
    {
        var vehicle = Owned();
        var ownershipStart = vehicle.VerifiedOwnership!.OwnershipStartDate;
        Fails(() => vehicle.CreateOperatingAgreement(Carrier, AgreementType.Lease, Today, Today.AddDays(-1), null, OwnerUser, Now), "Agreement.DatesInvalid");
        Fails(() => vehicle.CreateOperatingAgreement(Carrier, AgreementType.Lease, ownershipStart.AddDays(-1), null, null, OwnerUser, Now), "Agreement.StartsBeforeOwnership");
        Fails(() => vehicle.CreateOperatingAgreement(Carrier, AgreementType.OwnerOperated, Today, null, null, OwnerUser, Now), "Agreement.OperatorInvalid");
        Fails(() => vehicle.CreateOperatingAgreement(PartyReference.User(OwnerUser), AgreementType.Lease, Today, null, null, OwnerUser, Now), "Agreement.OperatorInvalid");

        var past = vehicle.CreateOperatingAgreement(Carrier, AgreementType.Lease, ownershipStart, Today.AddDays(-1), null, OwnerUser, Now);
        Fails(() => vehicle.SubmitOperatingAgreement(past.Id, Now), "Agreement.AlreadyEnded");
    }

    [Fact]
    public void Exclusive_rights_conflict_with_any_overlapping_active_agreement()
    {
        var vehicle = Owned();
        Activate(vehicle, Carrier, AgreementType.Lease, Today, Today.AddMonths(6));

        var overlapping = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.ServiceContract, Today.AddMonths(3), null, null, OwnerUser, Now);
        Fails(() => vehicle.SubmitOperatingAgreement(overlapping.Id, Now), "Agreement.Conflict");

        var afterwards = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.Affiliation, Today.AddMonths(6).AddDays(1), null, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(afterwards.Id, Now);
        Assert.Equal(AgreementStatus.PendingVerification, afterwards.Status);
    }

    [Fact]
    public void Non_exclusive_service_contracts_can_coexist()
    {
        var vehicle = Owned();
        Activate(vehicle, Carrier, AgreementType.ServiceContract, Today);
        var second = Activate(vehicle, PartyReference.Organization(Guid.CreateVersion7()), AgreementType.ServiceContract, Today);

        Assert.Equal(2, vehicle.AgreementsInEffectOn(Today).Count);
        Assert.Equal(AgreementStatus.Active, second.Status);
    }

    [Fact]
    public void Verification_rechecks_conflicts_that_arose_while_pending()
    {
        var vehicle = Owned();
        var first = vehicle.CreateOperatingAgreement(Carrier, AgreementType.Lease, Today, null, null, OwnerUser, Now);
        var second = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.Lease, Today, null, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(first.Id, Now);
        vehicle.SubmitOperatingAgreement(second.Id, Now);

        vehicle.VerifyOperatingAgreement(first.Id, PlatformOperator, Now);
        Fails(() => vehicle.VerifyOperatingAgreement(second.Id, PlatformOperator, Now), "Agreement.Conflict");
    }

    [Fact]
    public void A_pending_agreement_of_a_previous_owner_cannot_be_activated()
    {
        var vehicle = Owned();
        var agreement = vehicle.CreateOperatingAgreement(Carrier, AgreementType.Lease, Today, null, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        var transfer = vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now);
        vehicle.VerifyOwnership(transfer.Id, PlatformOperator, Now);

        Fails(() => vehicle.VerifyOperatingAgreement(agreement.Id, PlatformOperator, Now), "Agreement.OwnerChanged");
    }

    [Fact]
    public void Active_agreements_expire_after_their_end_date_and_terminated_ones_keep_history()
    {
        var vehicle = Owned();
        var agreement = Activate(vehicle, Carrier, AgreementType.Lease, Today, Today.AddDays(10));

        Assert.Equal(AgreementStatus.Expired, agreement.StatusOn(Today.AddDays(11)));
        Assert.False(agreement.IsInEffectOn(Today.AddDays(11)));
        Assert.True(agreement.IsInEffectOn(Today.AddDays(10)));
        Assert.Equal(1, vehicle.ExpireLapsedAgreements(Now.AddDays(11)));
        Assert.Equal(AgreementStatus.Expired, agreement.Status);
        Fails(() => vehicle.TerminateOperatingAgreement(agreement.Id, OwnerUser, null, Now.AddDays(11)), "Agreement.NotTerminable");

        var next = Activate(vehicle, Carrier, AgreementType.Lease, Today.AddDays(11));
        vehicle.TerminateOperatingAgreement(next.Id, Operator, "Contract ended early.", Now);
        Assert.Equal(AgreementStatus.Terminated, next.Status);
        Assert.Equal("Contract ended early.", next.TerminationReason);
        Assert.Equal(2, vehicle.OperatingAgreements.Count);
    }
}
