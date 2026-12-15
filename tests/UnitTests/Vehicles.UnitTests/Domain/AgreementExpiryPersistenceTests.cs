using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.Domain.Ownerships;
using Vehicles.Domain.Vehicles;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Domain;

/// <summary>
/// Expiry is computed on read (<see cref="VehicleOperatingAgreement.StatusOn"/>) and stored by the next change of the
/// vehicle aggregate, whichever change it is: every mutator stores <c>EXPIRED</c> for lapsed active agreements and nothing
/// else (UTC dates, inclusive end date, open-ended agreements never expire, drafts and pending agreements keep their status).
/// </summary>
public sealed class AgreementExpiryPersistenceTests
{
    /// <summary>Eleven days after <see cref="Now"/>: the lapsed agreement ended yesterday, the other ends today.</summary>
    private static readonly DateTimeOffset Later = Now.AddDays(11);

    private static readonly DateOnly LaterDay = Today.AddDays(11);

    public static TheoryData<string> Mutations =>
    [
        "update specification",
        "change status to inactive",
        "decommission",
        "request ownership transfer",
        "withdraw ownership claim",
        "verify ownership transfer",
        "reject ownership transfer",
        "create agreement",
        "submit agreement",
        "verify agreement",
        "reject agreement",
        "terminate agreement",
        "record inspection",
        "submit inspection",
        "approve inspection",
        "reject inspection",
    ];

    [Theory]
    [MemberData(nameof(Mutations))]
    public void Every_change_of_the_vehicle_stores_lapsed_active_agreements_as_expired_and_nothing_else(string mutation)
    {
        var state = Scenario.Create();
        var act = state.Prepare(mutation);
        Assert.Equal(AgreementStatus.Active, state.Lapsed.Status);
        Assert.Equal(AgreementStatus.Expired, state.Lapsed.StatusOn(LaterDay));

        act();

        Assert.Equal(AgreementStatus.Expired, state.Lapsed.Status);
        Assert.Equal(Later, state.Lapsed.UpdatedAt);
        Assert.Null(state.Lapsed.TerminatedAt);
        var open = mutation == "decommission" ? AgreementStatus.Terminated : AgreementStatus.Active;
        Assert.Equal(open, state.EndsToday.Status);
        Assert.Equal(open, state.OpenEnded.Status);
        if (mutation != "decommission")
        {
            Assert.True(state.EndsToday.IsInEffectOn(LaterDay));
            Assert.True(state.OpenEnded.IsInEffectOn(LaterDay));
        }

        // Drafts and pending agreements past their end date do not expire; only the decommission terminates them.
        var lapsedOpen = mutation == "decommission" ? AgreementStatus.Terminated : AgreementStatus.Draft;
        Assert.Equal(lapsedOpen, state.LapsedDraft.Status);
        Assert.Equal(mutation == "decommission" ? AgreementStatus.Terminated : AgreementStatus.PendingVerification, state.LapsedPending.Status);
    }

    [Fact]
    public void Decommissioning_stores_lapsed_agreements_as_expired_and_terminates_only_those_still_open()
    {
        var state = Scenario.Create();

        state.Vehicle.ChangeStatus(VehicleStatus.Decommissioned, OwnerUser, Later);

        Assert.Equal(AgreementStatus.Expired, state.Lapsed.Status);
        Assert.Null(state.Lapsed.TerminationReason);
        Assert.Null(state.Lapsed.TerminatedByUserId);
        foreach (var agreement in new[] { state.EndsToday, state.OpenEnded, state.LapsedDraft, state.LapsedPending })
        {
            Assert.Equal(AgreementStatus.Terminated, agreement.Status);
            Assert.Equal("Vehicle decommissioned.", agreement.TerminationReason);
            Assert.Equal(OwnerUser, agreement.TerminatedByUserId);
            Assert.Equal(Later, agreement.TerminatedAt);
        }

        Assert.Equal(5, state.Vehicle.OperatingAgreements.Count);
        Assert.DoesNotContain(state.Vehicle.OperatingAgreements, a => a.Status == AgreementStatus.Active);
    }

    [Fact]
    public void The_end_date_is_inclusive_in_utc_and_open_ended_agreements_never_expire()
    {
        var state = Scenario.Create();

        // Last second of the end date (UTC): nothing has lapsed yet apart from the agreement that ended the day before.
        var lastSecond = new DateTimeOffset(LaterDay.ToDateTime(new TimeOnly(23, 59, 59)), TimeSpan.Zero);
        state.Vehicle.UpdateSpecification(Classify(Truck, Box), Spec(), lastSecond);
        Assert.Equal(AgreementStatus.Expired, state.Lapsed.Status);
        Assert.Equal(AgreementStatus.Active, state.EndsToday.Status);

        // The same instant expressed with an offset that puts it on the next local day is still the same UTC day.
        state.Vehicle.UpdateSpecification(Classify(Truck, Box), Spec(), lastSecond.ToOffset(TimeSpan.FromHours(7)));
        Assert.Equal(AgreementStatus.Active, state.EndsToday.Status);

        // The next UTC day it is stored as expired; the open-ended agreement stays active years later.
        state.Vehicle.UpdateSpecification(Classify(Truck, Box), Spec(), lastSecond.AddSeconds(1));
        Assert.Equal(AgreementStatus.Expired, state.EndsToday.Status);
        state.Vehicle.UpdateSpecification(Classify(Truck, Box), Spec(), Later.AddYears(20));
        Assert.Equal(AgreementStatus.Active, state.OpenEnded.Status);
        Assert.True(state.OpenEnded.IsInEffectOn(LaterDay.AddYears(20)));
    }

    [Fact]
    public void Storing_expiry_is_idempotent_and_does_not_touch_an_already_expired_agreement_again()
    {
        var state = Scenario.Create();

        Assert.Equal(1, state.Vehicle.ExpireLapsedAgreements(Later));
        Assert.Equal(0, state.Vehicle.ExpireLapsedAgreements(Later));

        var muchLater = Later.AddDays(1);
        state.Vehicle.UpdateSpecification(Classify(Truck, Box), Spec(), muchLater);
        state.Vehicle.ChangeStatus(VehicleStatus.Inactive, OwnerUser, muchLater);

        // Only the agreement that ended on LaterDay lapsed since; the first one keeps the moment it was stored.
        Assert.Equal(AgreementStatus.Expired, state.Lapsed.Status);
        Assert.Equal(Later, state.Lapsed.UpdatedAt);
        Assert.Equal(AgreementStatus.Expired, state.EndsToday.Status);
        Assert.Equal(muchLater, state.EndsToday.UpdatedAt);
        Assert.Equal(0, state.Vehicle.ExpireLapsedAgreements(muchLater));
    }

    [Fact]
    public void A_change_that_does_not_need_expiry_leaves_current_agreements_untouched()
    {
        var state = Scenario.Create();
        var updated = state.OpenEnded.UpdatedAt;

        state.Vehicle.UpdateSpecification(Classify(Truck, Box), Spec(), Now.AddDays(1));

        Assert.All(new[] { state.Lapsed, state.EndsToday, state.OpenEnded }, a => Assert.Equal(AgreementStatus.Active, a.Status));
        Assert.Equal(updated, state.OpenEnded.UpdatedAt);
    }

    [Fact]
    public void A_refused_change_of_a_decommissioned_vehicle_is_refused_before_anything_changes()
    {
        var state = Scenario.Create();
        state.Vehicle.ChangeStatus(VehicleStatus.Decommissioned, OwnerUser, Now);
        Assert.Equal(AgreementStatus.Terminated, state.Lapsed.Status);

        Fails(() => state.Vehicle.UpdateSpecification(Classify(Truck, Box), Spec(), Later), "Vehicle.Decommissioned");
        Assert.Equal(Now, state.Lapsed.UpdatedAt);
    }

    [Fact]
    public void Rejecting_a_lapsed_pending_agreement_rejects_it_and_only_stores_expiry_for_active_ones()
    {
        var state = Scenario.Create();

        state.Vehicle.RejectOperatingAgreement(state.LapsedPending.Id, PlatformOperator, "Contract period is over.", Later);

        Assert.Equal(AgreementStatus.Rejected, state.LapsedPending.Status);
        Assert.Equal("Contract period is over.", state.LapsedPending.RejectionReason);
        Assert.Equal(AgreementStatus.Expired, state.Lapsed.Status);
        Assert.Equal(AgreementStatus.Draft, state.LapsedDraft.Status);
        Fails(() => state.Vehicle.SubmitOperatingAgreement(state.LapsedDraft.Id, Later), "Agreement.AlreadyEnded");
    }

    /// <summary>
    /// A verified vehicle with, as of <see cref="Now"/>: three active service contracts (ending on day 10, ending on day 11,
    /// open-ended), a draft and a pending agreement both ending on day 10. Service contracts never conflict, so every
    /// mutation is possible on day 11.
    /// </summary>
    private sealed record Scenario(
        Vehicle Vehicle,
        VehicleOperatingAgreement Lapsed,
        VehicleOperatingAgreement EndsToday,
        VehicleOperatingAgreement OpenEnded,
        VehicleOperatingAgreement LapsedDraft,
        VehicleOperatingAgreement LapsedPending)
    {
        public static Scenario Create()
        {
            var vehicle = Owned();
            var lapsedDraft = vehicle.CreateOperatingAgreement(NewCarrier(), AgreementType.ServiceContract, Today, Today.AddDays(10), null, OwnerUser, Now);
            var lapsedPending = vehicle.CreateOperatingAgreement(NewCarrier(), AgreementType.ServiceContract, Today, Today.AddDays(10), null, OwnerUser, Now);
            vehicle.SubmitOperatingAgreement(lapsedPending.Id, Now);
            return new Scenario(
                vehicle,
                Active(vehicle, Today.AddDays(10)),
                Active(vehicle, Today.AddDays(11)),
                Active(vehicle, null),
                lapsedDraft,
                lapsedPending);
        }

        /// <summary>Sets up what <paramref name="mutation"/> needs (as of <see cref="Now"/>) and returns it, run at <see cref="Later"/>.</summary>
        public Action Prepare(string mutation)
        {
            switch (mutation)
            {
                case "update specification":
                    return () => Vehicle.UpdateSpecification(Classify(Truck, Flatbed), Spec(), Later);
                case "change status to inactive":
                    return () => Vehicle.ChangeStatus(VehicleStatus.Inactive, OwnerUser, Later);
                case "decommission":
                    return () => Vehicle.ChangeStatus(VehicleStatus.Decommissioned, OwnerUser, Later);
                case "request ownership transfer":
                    return () => Vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Later);
                case "withdraw ownership claim":
                    var withdrawn = Transfer();
                    return () => Vehicle.WithdrawOwnershipClaim(withdrawn.Id, Later);
                case "verify ownership transfer":
                    var verified = Transfer();
                    return () => Vehicle.VerifyOwnership(verified.Id, PlatformOperator, Later);
                case "reject ownership transfer":
                    var rejected = Transfer();
                    return () => Vehicle.RejectOwnership(rejected.Id, PlatformOperator, "Proof missing.", Later);
                case "create agreement":
                    return () => Vehicle.CreateOperatingAgreement(NewCarrier(), AgreementType.ServiceContract, LaterDay, null, null, OwnerUser, Later);
                case "submit agreement":
                    var draft = Draft();
                    return () => Vehicle.SubmitOperatingAgreement(draft.Id, Later);
                case "verify agreement":
                    var toVerify = Pending();
                    return () => Vehicle.VerifyOperatingAgreement(toVerify.Id, PlatformOperator, Later);
                case "reject agreement":
                    var toReject = Pending();
                    return () => Vehicle.RejectOperatingAgreement(toReject.Id, PlatformOperator, "Missing contract.", Later);
                case "terminate agreement":
                    var toTerminate = Draft();
                    return () => Vehicle.TerminateOperatingAgreement(toTerminate.Id, OwnerUser, null, Later);
                case "record inspection":
                    return () => Vehicle.RecordInspection(Inspection("KD-LATER"), null, OwnerUser, Later);
                case "submit inspection":
                    var recorded = Vehicle.RecordInspection(Inspection("KD-SUBMIT"), null, OwnerUser, Now);
                    return () => Vehicle.SubmitInspection(recorded.Id, Later);
                case "approve inspection":
                    var toApprove = SubmittedInspection("KD-APPROVE");
                    return () => Vehicle.ApproveInspection(toApprove, PlatformOperator, Later);
                case "reject inspection":
                    var toRejectInspection = SubmittedInspection("KD-REJECT");
                    return () => Vehicle.RejectInspection(toRejectInspection, PlatformOperator, "Unreadable.", Later);
                default:
                    throw new ArgumentOutOfRangeException(nameof(mutation), mutation, null);
            }
        }

        private static PartyReference NewCarrier() => PartyReference.Organization(Guid.CreateVersion7());

        private static VehicleOperatingAgreement Active(Vehicle vehicle, DateOnly? end)
        {
            var agreement = vehicle.CreateOperatingAgreement(NewCarrier(), AgreementType.ServiceContract, Today, end, null, OwnerUser, Now);
            vehicle.SubmitOperatingAgreement(agreement.Id, Now);
            return vehicle.VerifyOperatingAgreement(agreement.Id, PlatformOperator, Now);
        }

        private VehicleOwnership Transfer() => Vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now);

        private VehicleOperatingAgreement Draft() =>
            Vehicle.CreateOperatingAgreement(NewCarrier(), AgreementType.ServiceContract, Today, null, null, OwnerUser, Now);

        private VehicleOperatingAgreement Pending()
        {
            var agreement = Draft();
            return Vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        }

        private Guid SubmittedInspection(string number)
        {
            var inspection = Vehicle.RecordInspection(Inspection(number), null, OwnerUser, Now);
            return Vehicle.SubmitInspection(inspection.Id, Now).Id;
        }
    }
}
