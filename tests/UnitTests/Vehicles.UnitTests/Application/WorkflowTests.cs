using Organizations.Contracts;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Agreements;
using Vehicles.Application.Inspections;
using Vehicles.Application.Ownerships;
using Vehicles.Application.Reminders;
using Vehicles.Application.Vehicles;
using Vehicles.Contracts;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Ownerships;
using Vehicles.Domain.Reminders;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

public sealed class WorkflowTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task A_licence_plate_is_registered_once_and_a_lost_race_is_a_conflict()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        await harness.RegisterAsync(plate: "51C-123.45");

        harness.SignInNewUser();
        var duplicate = await harness.Register().HandleAsync(new RegisterVehicleCommand("51c 12345", VehiclesTestHarness.Spec(), "USER", null, Today), None);
        Assert.Equal("Vehicle.LicensePlateInUse", duplicate.Error!.Code);

        harness.Store.PlanSaveOutcome(SaveOutcome.UniqueConstraintViolation);
        var race = await harness.Register().HandleAsync(new RegisterVehicleCommand("29LD12345", VehiclesTestHarness.Spec(), "USER", null, Today), None);
        Assert.Equal("Vehicle.LicensePlateInUse", race.Error!.Code);

        var invalid = await harness.Register().HandleAsync(new RegisterVehicleCommand("12345", VehiclesTestHarness.Spec(), "USER", null, Today), None);
        Assert.Equal("Vehicle.LicensePlateInvalid", invalid.Error!.Code);

        var incompatible = await harness.Register().HandleAsync(new RegisterVehicleCommand("30A99999", VehiclesTestHarness.Spec("TRACTOR", "BOX"), "USER", null, Today), None);
        Assert.Equal("Vehicle.BodyTypeNotAllowed", incompatible.Error!.Code);
    }

    [Fact]
    public async Task Registration_records_the_claim_and_audit_entries_in_one_save()
    {
        var harness = new VehiclesTestHarness();
        var user = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();

        Assert.Equal(1, harness.Store.SaveCount);
        Assert.Equal(user, vehicle.Ownerships.Single().OwnerUserId);
        Assert.Equal([VehicleAuditAction.VehicleRegistered, VehicleAuditAction.OwnershipClaimed], harness.Store.AuditEntries.Select(e => e.Action));
    }

    [Fact]
    public async Task Transfers_need_an_existing_active_new_owner_and_take_effect_only_when_verified()
    {
        var harness = new VehiclesTestHarness();
        var owner = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();

        var unverified = await Assert.ThrowsAsync<BuildingBlocks.Domain.DomainException>(() =>
            harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", harness.NewUser(), null, Today, null), None));
        Assert.Equal("Ownership.NotVerified", unverified.Code);
        await harness.VerifyPendingOwnershipAsync(vehicle);

        Assert.Equal("Party.NotFound", (await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", Guid.CreateVersion7(), null, Today, null), None)).Error!.Code);
        Assert.Equal("Party.NotFound", (await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", harness.NewUser(active: false), null, Today, null), None)).Error!.Code);
        var closed = harness.NewOrganization(status: OrganizationStatusCodes.Closed);
        Assert.Equal("Party.NotFound", (await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "ORGANIZATION", null, closed, Today, null), None)).Error!.Code);
        Assert.Equal("Party.TypeInvalid", (await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "ORGANIZATION", harness.NewUser(), null, Today, null), None)).Error!.Code);

        var buyer = harness.NewOrganization();
        var buyerAdmin = harness.NewMember(buyer, OrganizationRoleCodes.Admin);
        var transfer = await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "ORGANIZATION", null, buyer, Today, null), None);
        Assert.Equal("PENDING_VERIFICATION", transfer.Value.Status);

        // The buyer gains nothing before verification; the seller keeps managing the vehicle.
        harness.SignIn(buyerAdmin);
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);

        harness.SignIn(owner);
        Assert.True((await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyOwnershipAsync(vehicle.Id, transfer.Value.Id, None))).IsSuccess);
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);

        harness.SignIn(buyerAdmin);
        Assert.Equal("MANAGER", (await harness.Queries().GetAsync(vehicle.Id, None)).Value.Relation);
        var history = await harness.Ownerships().ListHistoryAsync(vehicle.Id, null, null, None);
        Assert.Equal(["VERIFIED", "ENDED"], history.Value.Items.Select(o => o.Status));
    }

    [Fact]
    public async Task Reviewers_cannot_verify_what_they_or_their_organization_requested_or_are_party_to()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        var owner = harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);
        var claimId = vehicle.PendingOwnershipClaim!.Id;

        Assert.Equal("Verification.SelfVerification", (await harness.Verification().VerifyOwnershipAsync(vehicle.Id, claimId, None)).Error!.Code);

        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Member));
        Assert.Equal("Verification.SelfVerification", (await harness.Verification().VerifyOwnershipAsync(vehicle.Id, claimId, None)).Error!.Code);

        harness.SignIn(owner);
        Assert.Equal("Verification.ReasonRequired", (await harness.AsPlatformOperatorAsync(() => harness.Verification().RejectOwnershipAsync(vehicle.Id, claimId, " ", None))).Error!.Code);
        Assert.Equal(OwnershipStatus.PendingVerification, vehicle.PendingOwnershipClaim!.Status);
        Assert.Equal("Ownership.NotFound", (await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyOwnershipAsync(vehicle.Id, Guid.CreateVersion7(), None))).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyOwnershipAsync(Guid.CreateVersion7(), claimId, None))).Error!.Code);
    }

    [Fact]
    public async Task Agreements_take_the_owner_from_verified_ownership_and_validate_the_operator()
    {
        var harness = new VehiclesTestHarness();
        var owner = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);

        Assert.Equal("Party.NotFound", (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "LEASE", "ORGANIZATION", null, Guid.CreateVersion7(), Today, null, null), None)).Error!.Code);
        Assert.Equal("Agreement.TypeInvalid", (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "RENTAL", null, null, null, Today, null, null), None)).Error!.Code);

        var ownerOperated = await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "OWNER_OPERATED", null, null, null, Today, null, null), None);
        Assert.Equal(owner, ownerOperated.Value.OperatorUserId);
        Assert.Equal(owner, ownerOperated.Value.OwnerUserId);
        Assert.Equal("DRAFT", ownerOperated.Value.Status);
        Assert.Null(ownerOperated.Value.VerifiedAt);

        // A draft cannot be verified: it must be submitted first.
        var notSubmitted = await Assert.ThrowsAsync<BuildingBlocks.Domain.DomainException>(() =>
            harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicle.Id, ownerOperated.Value.Id, None)));
        Assert.Equal("Agreement.NotPending", notSubmitted.Code);
        Assert.Null(harness.Store.Vehicles.Single().FindAgreementOrNull(ownerOperated.Value.Id)!.VerifiedAt);
    }

    [Fact]
    public async Task Approving_an_inspection_schedules_one_reminder_and_a_newer_one_supersedes_it()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();

        var first = await RecordAndSubmit(harness, vehicle.Id, "KD-1", Now.AddDays(-30), Now.AddDays(60));
        Assert.True((await harness.AsPlatformOperatorAsync(() => harness.Verification().ApproveInspectionAsync(vehicle.Id, first, None))).IsSuccess);
        var reminder = Assert.Single(harness.Store.Reminders);
        Assert.Equal(first, reminder.InspectionId);
        Assert.Equal(Now.AddDays(45), reminder.DueAt);

        var second = await RecordAndSubmit(harness, vehicle.Id, "KD-2", Now.AddDays(-1), Now.AddMonths(12));
        Assert.True((await harness.AsPlatformOperatorAsync(() => harness.Verification().ApproveInspectionAsync(vehicle.Id, second, None))).IsSuccess);

        Assert.Equal(2, harness.Store.Reminders.Count);
        Assert.Equal(ReminderSuppressionReason.Superseded, harness.Store.Reminders.Single(r => r.InspectionId == first).SuppressionReason);
        Assert.Equal(ReminderStatus.Pending, harness.Store.Reminders.Single(r => r.InspectionId == second).Status);

        var current = await harness.Inspections().GetCurrentAsync(vehicle.Id, None);
        Assert.Equal(second, current.Value.Inspection.Id);
        Assert.True(current.Value.IsValid);

        Assert.True((await harness.Commands().ChangeStatusAsync(vehicle.Id, "DECOMMISSIONED", None)).IsSuccess);
        Assert.All(harness.Store.Reminders, r => Assert.Equal(ReminderStatus.Suppressed, r.Status));
    }

    [Fact]
    public async Task Approving_an_already_expired_inspection_schedules_no_reminder()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        var expired = await RecordAndSubmit(harness, vehicle.Id, "KD-OLD", Now.AddMonths(-7), Now.AddDays(-2));

        Assert.True((await harness.AsPlatformOperatorAsync(() => harness.Verification().ApproveInspectionAsync(vehicle.Id, expired, None))).IsSuccess);

        Assert.Empty(harness.Store.Reminders);
        Assert.False((await harness.Inspections().GetCurrentAsync(vehicle.Id, None)).Value.IsValid);
    }

    [Fact]
    public void The_reminder_event_names_the_owner_at_dispatch_time_and_uses_the_reminder_id_for_idempotency()
    {
        var vehicle = Owned();
        var inspection = ApprovedInspection(vehicle, Inspection(expiresAt: Now.AddDays(10)));
        var reminder = InspectionExpiryReminder.ScheduleFor(inspection, Now)!;

        var integrationEvent = InspectionReminderEvents.Create(reminder, vehicle, Now)!;

        Assert.Equal(reminder.Id, integrationEvent.EventId);
        Assert.Equal("USER", integrationEvent.OwnerType);
        Assert.Equal(OwnerUser, integrationEvent.OwnerId);
        Assert.Equal(10, integrationEvent.DaysUntilExpiry);
        // Without a verified owner there is nobody to notify: no event.
        var unowned = Registered();
        var unownedReminder = InspectionExpiryReminder.ScheduleFor(ApprovedInspection(unowned, Inspection(expiresAt: Now.AddDays(10))), Now)!;
        Assert.Null(InspectionReminderEvents.Create(unownedReminder, unowned, Now));
        Assert.Throws<ArgumentException>(() => InspectionReminderEvents.Create(unownedReminder, vehicle, Now));
    }

    [Fact]
    public async Task Eligibility_is_reported_with_reasons_and_invalid_requirements_are_rejected()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();

        var pending = await harness.Eligibility().HandleAsync(vehicle.Id, new VehicleRequirements(MinPayloadCapacity: 9_000m), None);
        Assert.Equal(VehicleEligibilityOutcomes.Ineligible, pending.Value.Outcome);
        Assert.Equal(["OWNERSHIP_NOT_VERIFIED", "OWNERSHIP_PENDING_VERIFICATION", "NO_ACTIVE_OPERATING_AGREEMENT", "NO_APPROVED_INSPECTION", "PAYLOAD_CAPACITY_INSUFFICIENT"], pending.Value.Reasons.Select(r => r.Code));

        await harness.VerifyPendingOwnershipAsync(vehicle);
        var agreement = await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "OWNER_OPERATED", null, null, null, Today, null, null), None);
        await harness.Agreements().SubmitAsync(vehicle.Id, agreement.Value.Id, None);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicle.Id, agreement.Value.Id, None));
        var inspection = await RecordAndSubmit(harness, vehicle.Id, "KD-1", Now.AddDays(-1), Now.AddMonths(6));
        await harness.AsPlatformOperatorAsync(() => harness.Verification().ApproveInspectionAsync(vehicle.Id, inspection, None));

        var eligible = await harness.Eligibility().HandleAsync(vehicle.Id, new VehicleRequirements(VehicleTypeCodes: ["truck"], BodyTypeCodes: ["BOX"], MinPayloadCapacity: 5_000m), None);
        Assert.Equal(VehicleEligibilityOutcomes.Eligible, eligible.Value.Outcome);
        Assert.Empty(eligible.Value.Reasons);

        Assert.Equal("Vehicle.VehicleTypeUnknown", (await harness.Eligibility().HandleAsync(vehicle.Id, new VehicleRequirements(VehicleTypeCodes: ["SPACESHIP"]), None)).Error!.Code);
        Assert.Equal("Party.TypeInvalid", (await harness.Eligibility().HandleAsync(vehicle.Id, new VehicleRequirements(OperatorType: "USER"), None)).Error!.Code);
    }

    private static async Task<Guid> RecordAndSubmit(VehiclesTestHarness harness, Guid vehicleId, string number, DateTimeOffset inspectedAt, DateTimeOffset expiresAt)
    {
        var recorded = await harness.Inspections().RecordAsync(new RecordInspectionCommand(vehicleId, number, "Centre 29-01", inspectedAt, "PASSED", inspectedAt, expiresAt, null), None);
        Assert.True(recorded.IsSuccess, recorded.Error?.Code);
        Assert.True((await harness.Inspections().SubmitAsync(vehicleId, recorded.Value.Id, None)).IsSuccess);
        return recorded.Value.Id;
    }
}
