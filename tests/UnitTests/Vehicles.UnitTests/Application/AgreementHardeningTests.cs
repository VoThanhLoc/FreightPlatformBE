using BuildingBlocks.Domain;
using Organizations.Contracts;
using Vehicles.Application.Agreements;
using Vehicles.Application.Eligibility;
using Vehicles.Application.Ownerships;
using Vehicles.Contracts;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// Edge cases of operating agreements pinned before client integration: submit and terminate refusal order, conflicts at
/// the inclusive date boundaries and between rights types, and the dates at which an agreement starts and stops granting
/// operator access (to the vehicle and, through <c>IVehicleDirectory</c>, to driver assignment).
/// </summary>
public sealed class AgreementHardeningTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly PartyReference Carrier = PartyReference.Organization(Guid.CreateVersion7());

    [Fact]
    public async Task Submit_refuses_in_order_relation_permission_active_party_then_the_agreement()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        var owner = harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var draft = (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "LEASE", "USER", harness.NewUser(), null, Today, null, null), None)).Value;

        // No relation: 404 whatever the agreement id, so neither vehicle nor agreement ids can be probed.
        harness.SignInNewUser();
        Assert.Equal("Vehicle.NotFound", (await harness.Agreements().SubmitAsync(vehicle.Id, draft.Id, None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Agreements().SubmitAsync(vehicle.Id, Guid.CreateVersion7(), None)).Error!.Code);

        // The draft's operator is no relation of the vehicle yet (nothing in effect): 404 as well.
        harness.SignIn(draft.OperatorUserId!.Value);
        Assert.Equal("Vehicle.NotFound", (await harness.Agreements().SubmitAsync(vehicle.Id, draft.Id, None)).Error!.Code);

        // A member without VEHICLES.AGREEMENT.MANAGE: 403, before the agreement is even looked up.
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Manager));
        Assert.Equal("Vehicle.Forbidden", (await harness.Agreements().SubmitAsync(vehicle.Id, Guid.CreateVersion7(), None)).Error!.Code);

        // An inactive managing party: 422, also before the agreement.
        harness.SignIn(owner);
        harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Suspended);
        Assert.Equal("Vehicle.PartyNotActive", (await harness.Agreements().SubmitAsync(vehicle.Id, Guid.CreateVersion7(), None)).Error!.Code);
        harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Active);

        Assert.Equal("Agreement.NotFound", (await harness.Agreements().SubmitAsync(vehicle.Id, Guid.CreateVersion7(), None)).Error!.Code);
        Assert.True((await harness.Agreements().SubmitAsync(vehicle.Id, draft.Id, None)).IsSuccess);

        // Only a draft can be submitted.
        var again = await Assert.ThrowsAsync<DomainException>(() => harness.Agreements().SubmitAsync(vehicle.Id, draft.Id, None));
        Assert.Equal("Agreement.NotDraft", again.Code);
    }

    [Fact]
    public void Submit_accepts_an_end_date_of_today_and_refuses_one_in_the_past()
    {
        var vehicle = Owned();
        var endsToday = vehicle.CreateOperatingAgreement(Carrier, AgreementType.Lease, Today.AddDays(-5), Today, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(endsToday.Id, Now);
        Assert.Equal(AgreementStatus.PendingVerification, endsToday.Status);

        var endedYesterday = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.ServiceContract, Today.AddDays(-5), Today.AddDays(-1), null, OwnerUser, Now);
        Fails(() => vehicle.SubmitOperatingAgreement(endedYesterday.Id, Now), "Agreement.AlreadyEnded");
    }

    [Fact]
    public async Task Submit_and_terminate_on_a_decommissioned_vehicle_are_refused_by_the_vehicle_state_first()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var draft = (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "LEASE", "USER", harness.NewUser(), null, Today, null, null), None)).Value;
        Assert.True((await harness.Commands().ChangeStatusAsync(vehicle.Id, "DECOMMISSIONED", None)).IsSuccess);

        // Decommissioning terminated the draft; the vehicle state is still what both use cases report.
        Assert.Equal("TERMINATED", (await harness.Agreements().GetAsync(vehicle.Id, draft.Id, None)).Value.Status);
        Assert.Equal("Vehicle.Decommissioned", (await Assert.ThrowsAsync<DomainException>(() => harness.Agreements().SubmitAsync(vehicle.Id, draft.Id, None))).Code);
        Assert.Equal("Vehicle.Decommissioned", (await Assert.ThrowsAsync<DomainException>(() => harness.Agreements().TerminateAsync(vehicle.Id, draft.Id, "\u0001", None))).Code);
    }

    [Fact]
    public async Task Terminate_checks_the_status_before_the_reason_and_an_invalid_reason_changes_nothing()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var agreement = (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "LEASE", "USER", harness.NewUser(), null, Today, null, null), None)).Value;

        // CanTerminate does not cover request input: the reason is validated by terminate itself.
        Assert.True((await harness.Agreements().GetAsync(vehicle.Id, agreement.Id, None)).Value.CanTerminate);
        var invalid = await Assert.ThrowsAsync<DomainException>(() => harness.Agreements().TerminateAsync(vehicle.Id, agreement.Id, "Ended\u0007", None));
        Assert.Equal("Agreement.ReasonInvalid", invalid.Code);
        var unchanged = (await harness.Agreements().GetAsync(vehicle.Id, agreement.Id, None)).Value;
        Assert.Equal(("DRAFT", true), (unchanged.Status, unchanged.CanTerminate));

        // The limit is 500 characters after surrounding whitespace is collapsed.
        var terminated = await harness.Agreements().TerminateAsync(vehicle.Id, agreement.Id, $"  {new string('x', 500)}  ", None);
        Assert.Equal(500, terminated.Value.TerminationReason!.Length);

        // Once terminated, the status is reported before an invalid reason.
        var notTerminable = await Assert.ThrowsAsync<DomainException>(() => harness.Agreements().TerminateAsync(vehicle.Id, agreement.Id, "Ended\u0007", None));
        Assert.Equal("Agreement.NotTerminable", notTerminable.Code);
    }

    [Fact]
    public void Exclusive_rights_conflict_on_a_shared_end_day_and_with_an_active_service_contract()
    {
        var vehicle = Owned();
        Activate(vehicle, Carrier, AgreementType.Lease, Today, Today.AddDays(10));

        // Dates are inclusive: starting on the other agreement's end date overlaps it by one day.
        var sameDay = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.Affiliation, Today.AddDays(10), null, null, OwnerUser, Now);
        Fails(() => vehicle.SubmitOperatingAgreement(sameDay.Id, Now), "Agreement.Conflict");

        // A non-exclusive service contract conflicts with an exclusive agreement both ways.
        var other = Owned();
        Activate(other, Carrier, AgreementType.ServiceContract, Today);
        foreach (var (party, type) in new[]
        {
            (PartyReference.Organization(Guid.CreateVersion7()), AgreementType.Lease),
            (PartyReference.Organization(Guid.CreateVersion7()), AgreementType.Affiliation),
            (PartyReference.User(OwnerUser), AgreementType.OwnerOperated),
        })
        {
            var exclusive = other.CreateOperatingAgreement(party, type, Today.AddMonths(1), Today.AddMonths(2), null, OwnerUser, Now);
            Fails(() => other.SubmitOperatingAgreement(exclusive.Id, Now), "Agreement.Conflict");
        }
    }

    [Fact]
    public void Only_an_agreement_active_today_conflicts_terminated_rejected_and_expired_ones_do_not()
    {
        var vehicle = Owned();
        var terminated = Activate(vehicle, Carrier, AgreementType.Lease, Today);
        vehicle.TerminateOperatingAgreement(terminated.Id, OwnerUser, null, Now);

        var rejected = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.Lease, Today, null, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(rejected.Id, Now);
        vehicle.RejectOperatingAgreement(rejected.Id, PlatformOperator, "Missing contract.", Now);

        var expiring = Activate(vehicle, PartyReference.Organization(Guid.CreateVersion7()), AgreementType.Lease, Today, Today.AddDays(3));
        var later = Now.AddDays(5);

        // On a later day the expired lease no longer blocks an exclusive agreement whose period overlaps it. (Created today:
        // any change on the later day stores the lease as expired, and the aggregate's clock never runs backwards.)
        var replacement = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.Lease, Today, null, null, OwnerUser, Now);
        Fails(() => vehicle.SubmitOperatingAgreement(replacement.Id, Now), "Agreement.Conflict");
        vehicle.SubmitOperatingAgreement(replacement.Id, later);
        vehicle.VerifyOperatingAgreement(replacement.Id, PlatformOperator, later);
        Assert.Equal(AgreementStatus.Expired, expiring.Status);
        Assert.Equal(AgreementStatus.Active, replacement.Status);
    }

    [Fact]
    public void A_previous_owners_active_agreement_blocks_the_new_owner_until_it_is_terminated()
    {
        var vehicle = Owned();
        var old = Activate(vehicle, Carrier, AgreementType.Lease, Today);
        var buyer = PartyReference.User(Guid.CreateVersion7());
        var transfer = vehicle.RequestOwnershipTransfer(buyer, Today, null, OwnerUser, Now);
        vehicle.VerifyOwnership(transfer.Id, PlatformOperator, Now);

        // It authorizes nothing any more, but still counts as a conflict (documented: the new owner terminates it first).
        Assert.Empty(vehicle.AuthorizedAgreementsOn(Today));
        var mine = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.Lease, Today, null, null, buyer.Id, Now);
        Assert.Equal(buyer, mine.Owner);
        Fails(() => vehicle.SubmitOperatingAgreement(mine.Id, Now), "Agreement.Conflict");

        vehicle.TerminateOperatingAgreement(old.Id, buyer.Id, "Vehicle sold.", Now);
        vehicle.SubmitOperatingAgreement(mine.Id, Now);
        vehicle.VerifyOperatingAgreement(mine.Id, PlatformOperator, Now);
        Assert.Equal([mine], vehicle.AuthorizedAgreementsOn(Today));
    }

    [Fact]
    public async Task An_agreement_grants_operator_access_and_driver_assignment_only_within_its_inclusive_dates()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var operatorUser = harness.NewUser();
        var start = Today.AddDays(10);
        var end = Today.AddDays(20);
        var lease = (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "LEASE", "USER", operatorUser, null, start, end, null), None)).Value;
        await harness.Agreements().SubmitAsync(vehicle.Id, lease.Id, None);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicle.Id, lease.Id, None));
        var directory = new VehicleDirectory(harness.Store, harness.Store, harness.Clock);
        harness.SignIn(operatorUser);

        async Task<bool> OperatesOnAsync(DateOnly day)
        {
            harness.Clock.UtcNow = Now.AddDays(day.DayNumber - Today.DayNumber);
            var vehicleAccess = await harness.Queries().GetAsync(vehicle.Id, None);
            var listed = (await harness.Queries().ListAsync(null, null, null, null, null, null, None)).Value.TotalCount == 1;
            var authorized = (await directory.GetVehicleFactsAsync(vehicle.Id, None))!.AuthorizedOperators.Contains(new("USER", operatorUser));
            Assert.True(vehicleAccess.IsSuccess == listed && listed == authorized, $"{day}: access {vehicleAccess.IsSuccess}, listed {listed}, directory {authorized}");
            return authorized;
        }

        // ACTIVE but not started: no access, not listed, not an authorized operator for driver assignment.
        Assert.Equal("ACTIVE", (await harness.Agreements().GetAsync(vehicle.Id, lease.Id, None)).Value.Status);
        Assert.False(await OperatesOnAsync(Today));
        Assert.False(await OperatesOnAsync(start.AddDays(-1)));
        Assert.True(await OperatesOnAsync(start));
        Assert.True(await OperatesOnAsync(end));
        Assert.False(await OperatesOnAsync(end.AddDays(1)));
        Assert.Equal("EXPIRED", (await harness.Agreements().GetAsync(vehicle.Id, lease.Id, None)).Value.Status);
    }

    [Fact]
    public async Task Terminated_and_previous_owner_agreements_authorize_no_operator_for_other_modules()
    {
        var harness = new VehiclesTestHarness();
        var seller = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var directory = new VehicleDirectory(harness.Store, harness.Store, harness.Clock);
        var first = harness.NewUser();
        var second = harness.NewUser();
        var terminated = await ActiveAsync(harness, vehicle.Id, new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", first, null, Today, null, null));
        await ActiveAsync(harness, vehicle.Id, new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", second, null, Today, null, null));
        Assert.Equal(new[] { new VehicleParty("USER", first), new VehicleParty("USER", second) }, (await directory.GetVehicleFactsAsync(vehicle.Id, None))!.AuthorizedOperators.OrderBy(p => p.PartyId == second));

        Assert.True((await harness.Agreements().TerminateAsync(vehicle.Id, terminated, null, None)).IsSuccess);
        Assert.Equal(new[] { new VehicleParty("USER", second) }, (await directory.GetVehicleFactsAsync(vehicle.Id, None))!.AuthorizedOperators);

        var buyer = harness.NewUser();
        var transfer = await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", buyer, null, Today, null), None);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyOwnershipAsync(vehicle.Id, transfer.Value.Id, None));

        // The remaining agreement was granted by the seller: still ACTIVE on record, but it authorizes nobody now.
        var facts = (await directory.GetVehicleFactsAsync(vehicle.Id, None))!;
        Assert.Equal(new VehicleParty("USER", buyer), facts.VerifiedOwner);
        Assert.Empty(facts.AuthorizedOperators);
        harness.SignIn(seller);
        Assert.Contains((await harness.Agreements().ListMineAsync("OWNER", "ACTIVE", null, null, None)).Value.Items, a => a.OperatorUserId == second);
    }

    [Fact]
    public async Task After_a_transfer_the_previous_owner_members_without_agreement_rights_get_403_from_list_and_detail_alike()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var lease = await ActiveAsync(harness, vehicle.Id, new CreateAgreementCommand(vehicle.Id, "LEASE", "USER", harness.NewUser(), null, Today, null, null));
        var transfer = await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", harness.NewUser(), null, Today, null), None);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyOwnershipAsync(vehicle.Id, transfer.Value.Id, None));

        // A DRIVER of the selling organization: party to the agreement (owner side), no VEHICLES.AGREEMENT.READ.
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Driver));
        Assert.Equal("Vehicle.Forbidden", (await harness.Agreements().GetAsync(vehicle.Id, lease, None)).Error!.Code);
        Assert.Equal("Vehicle.Forbidden", (await harness.Agreements().ListForVehicleAsync(vehicle.Id, null, null, null, None)).Error!.Code);
        Assert.Equal("Vehicle.Forbidden", (await harness.Agreements().TerminateAsync(vehicle.Id, lease, null, None)).Error!.Code);

        // Its DISPATCHER reads the agreement (owner-side party with read rights) but cannot terminate it.
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Dispatcher));
        var listed = Assert.Single((await harness.Agreements().ListForVehicleAsync(vehicle.Id, null, null, null, None)).Value.Items);
        Assert.False(listed.CanTerminate);

        // Somebody unrelated still cannot tell the vehicle exists.
        harness.SignInNewUser();
        Assert.Equal("Vehicle.NotFound", (await harness.Agreements().ListForVehicleAsync(vehicle.Id, null, null, null, None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Agreements().GetAsync(vehicle.Id, lease, None)).Error!.Code);
    }

    [Fact]
    public void A_draft_of_a_previous_owner_cannot_be_submitted_and_owner_change_is_reported_before_dates_and_conflicts()
    {
        var vehicle = Owned();
        var active = Activate(vehicle, Carrier, AgreementType.Lease, Today);
        var draft = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.Lease, Today, null, null, OwnerUser, Now);
        var ended = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.ServiceContract, Today.AddDays(-5), Today.AddDays(-1), null, OwnerUser, Now);
        var buyer = PartyReference.User(Guid.CreateVersion7());
        var transfer = vehicle.RequestOwnershipTransfer(buyer, Today, null, OwnerUser, Now);
        vehicle.VerifyOwnership(transfer.Id, PlatformOperator, Now);

        // The draft would also conflict with the seller's lease, and the other has ended: the owner change is reported first.
        foreach (var obsolete in new[] { draft, ended })
        {
            Fails(() => vehicle.SubmitOperatingAgreement(obsolete.Id, Now), "Agreement.OwnerChanged");
            Assert.Equal(AgreementStatus.Draft, obsolete.Status);
            Assert.Null(obsolete.SubmittedAt);
        }

        // The new owner's own agreement submits as before (once the seller's exclusive lease no longer conflicts).
        var own = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), AgreementType.ServiceContract, Today, null, null, buyer.Id, Now);
        Fails(() => vehicle.SubmitOperatingAgreement(own.Id, Now), "Agreement.Conflict");
        vehicle.TerminateOperatingAgreement(active.Id, buyer.Id, null, Now);
        vehicle.SubmitOperatingAgreement(own.Id, Now);
        Assert.Equal(AgreementStatus.PendingVerification, own.Status);
    }

    [Fact]
    public async Task After_a_transfer_the_seller_cannot_reach_its_draft_and_the_buyer_cannot_submit_it()
    {
        var harness = new VehiclesTestHarness();
        var seller = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var draft = (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", harness.NewUser(), null, Today, null, null), None)).Value;
        var buyer = harness.NewUser();
        var transfer = await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", buyer, null, Today, null), None);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyOwnershipAsync(vehicle.Id, transfer.Value.Id, None));

        // The seller is no longer the managing party: submit is refused by the existing authorization (no relation).
        Assert.Equal("Vehicle.NotFound", (await harness.Agreements().SubmitAsync(vehicle.Id, draft.Id, None)).Error!.Code);

        // The buyer manages the vehicle but did not grant this agreement.
        harness.SignIn(buyer);
        var refused = await Assert.ThrowsAsync<DomainException>(() => harness.Agreements().SubmitAsync(vehicle.Id, draft.Id, None));
        Assert.Equal("Agreement.OwnerChanged", refused.Code);
        var unchanged = (await harness.Agreements().GetAsync(vehicle.Id, draft.Id, None)).Value;
        Assert.Equal("DRAFT", unchanged.Status);
        Assert.Null(unchanged.SubmittedAt);
        Assert.Empty((await harness.AsPlatformOperatorAsync(() => harness.Verification().ListPendingAgreementsAsync(null, null, None))).Value.Items);

        // Its own agreement goes through the unchanged workflow.
        var own = await ActiveAsync(harness, vehicle.Id, new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", harness.NewUser(), null, Today, null, null));
        Assert.Equal("ACTIVE", (await harness.Agreements().GetAsync(vehicle.Id, own, None)).Value.Status);
        harness.SignIn(seller);
        Assert.Equal("Vehicle.NotFound", (await harness.Agreements().SubmitAsync(vehicle.Id, own, None)).Error!.Code);
    }

    private static VehicleOperatingAgreement Activate(Vehicles.Domain.Vehicles.Vehicle vehicle, PartyReference operatorParty, AgreementType type, DateOnly start, DateOnly? end = null)
    {
        var agreement = vehicle.CreateOperatingAgreement(operatorParty, type, start, end, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        return vehicle.VerifyOperatingAgreement(agreement.Id, PlatformOperator, Now);
    }

    private static async Task<Guid> ActiveAsync(VehiclesTestHarness harness, Guid vehicleId, CreateAgreementCommand command)
    {
        var created = await harness.Agreements().CreateAsync(command, None);
        Assert.True(created.IsSuccess, created.Error?.Code);
        await harness.Agreements().SubmitAsync(vehicleId, created.Value.Id, None);
        var verified = await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicleId, created.Value.Id, None));
        Assert.True(verified.IsSuccess, verified.Error?.Code);
        return created.Value.Id;
    }
}
