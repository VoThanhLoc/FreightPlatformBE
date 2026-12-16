using Organizations.Contracts;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Agreements;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;
using Vehicles.Domain.Vehicles;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// The audit trail of agreement terminations: a manual termination records its reason as stored, and decommissioning
/// records one termination per agreement it actually terminated, next to the vehicle status change, in one commit.
/// </summary>
public sealed class AgreementTerminationAuditTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData("Contract ended early.", "Contract ended early.")]
    [InlineData("  Contract   ended  early.  ", "Contract ended early.")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    public async Task Manual_termination_audits_the_reason_as_stored_and_no_reason_as_none(string? reason, string? expected)
    {
        var (harness, owner, vehicle) = await OwnedVehicleAsync();
        var agreementId = await ActiveAsync(harness, vehicle);
        var before = harness.Store.AuditEntries.Count;

        var terminated = await harness.Agreements().TerminateAsync(vehicle.Id, agreementId, reason, None);

        Assert.True(terminated.IsSuccess, terminated.Error?.Code);
        Assert.Equal(expected, terminated.Value.TerminationReason);
        var entry = Assert.Single(harness.Store.AuditEntries.Skip(before));
        Assert.Equal(VehicleAuditAction.AgreementTerminated, entry.Action);
        Assert.Equal(vehicle.Id, entry.VehicleId);
        Assert.Equal(owner, entry.ActorUserId);
        Assert.Equal(agreementId, entry.TargetResourceId);
        Assert.Equal(harness.Clock.UtcNow, entry.OccurredAt);
        Assert.Equal(expected, entry.Details);

        var agreement = vehicle.FindAgreementOrNull(agreementId)!;
        Assert.Equal((AgreementStatus.Terminated, entry.OccurredAt, owner, entry.Details), (agreement.Status, agreement.TerminatedAt!.Value, agreement.TerminatedByUserId!.Value, agreement.TerminationReason));
    }

    [Fact]
    public async Task Manual_termination_audits_a_reason_of_the_maximum_length_whole()
    {
        var (harness, _, vehicle) = await OwnedVehicleAsync();
        var agreementId = await CreateAsync(harness, vehicle);
        var reason = new string('x', VehicleOperatingAgreement.ReasonMaxLength);

        Assert.True((await harness.Agreements().TerminateAsync(vehicle.Id, agreementId, reason, None)).IsSuccess);

        Assert.Equal(reason, harness.Store.AuditEntries.Last().Details);
    }

    [Fact]
    public async Task Decommissioning_audits_one_termination_per_agreement_it_terminated_with_the_actor_time_and_reason()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        var owner = harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var draft = await CreateAsync(harness, vehicle);
        var pending = await PendingAsync(harness, vehicle);
        var active = await ActiveAsync(harness, vehicle);
        var lapsing = await ActiveAsync(harness, vehicle, Today.AddDays(5));
        var terminatedEarlier = await CreateAsync(harness, vehicle);
        Assert.True((await harness.Agreements().TerminateAsync(vehicle.Id, terminatedEarlier, "Not needed.", None)).IsSuccess);
        var rejected = await PendingAsync(harness, vehicle);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().RejectAgreementAsync(vehicle.Id, rejected, "Missing contract.", None));

        // The lapsing agreement is past its end date: expired, not terminable. Another member decommissions.
        harness.Clock.UtcNow = Now.AddDays(6);
        var admin = harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Admin));
        var before = harness.Store.AuditEntries.Count;
        var saves = harness.Store.SaveCount;

        var result = await harness.Commands().ChangeStatusAsync(vehicle.Id, "DECOMMISSIONED", None);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal(saves + 1, harness.Store.SaveCount);
        var written = harness.Store.AuditEntries.Skip(before).ToList();
        Assert.Equal(4, written.Count);

        // The status change is still audited as before.
        var statusChanged = Assert.Single(written, e => e.Action == VehicleAuditAction.VehicleStatusChanged);
        Assert.Equal((vehicle.Id, admin, (Guid?)vehicle.Id, "DECOMMISSIONED", harness.Clock.UtcNow), (statusChanged.VehicleId, statusChanged.ActorUserId, statusChanged.TargetResourceId, statusChanged.Details, statusChanged.OccurredAt));

        // One termination entry per agreement actually terminated, matching what the agreement stores.
        var terminations = written.Where(e => e.Action == VehicleAuditAction.AgreementTerminated).ToList();
        Assert.Equal(new[] { draft, pending, active }.Order(), terminations.Select(e => e.TargetResourceId!.Value).Order());
        foreach (var entry in terminations)
        {
            var agreement = vehicle.FindAgreementOrNull(entry.TargetResourceId!.Value)!;
            Assert.Equal((vehicle.Id, admin, harness.Clock.UtcNow, "Vehicle decommissioned."), (entry.VehicleId, entry.ActorUserId, entry.OccurredAt, entry.Details));
            Assert.Equal((AgreementStatus.Terminated, entry.OccurredAt, admin, entry.Details), (agreement.Status, agreement.TerminatedAt!.Value, agreement.TerminatedByUserId!.Value, agreement.TerminationReason));
        }

        // The expired agreement is stored as expired, not terminated, and has no termination entry.
        var expired = vehicle.FindAgreementOrNull(lapsing)!;
        Assert.Equal((AgreementStatus.Expired, (DateTimeOffset?)null), (expired.Status, expired.TerminatedAt));
        Assert.DoesNotContain(harness.Store.AuditEntries, e => e.TargetResourceId == lapsing && e.Action == VehicleAuditAction.AgreementTerminated);

        // An agreement terminated before keeps its single entry; a rejected one gets none.
        var earlier = Assert.Single(harness.Store.AuditEntries, e => e.TargetResourceId == terminatedEarlier && e.Action == VehicleAuditAction.AgreementTerminated);
        Assert.Equal((owner, "Not needed."), (earlier.ActorUserId, earlier.Details));
        Assert.Equal("Not needed.", vehicle.FindAgreementOrNull(terminatedEarlier)!.TerminationReason);
        Assert.Equal(AgreementStatus.Rejected, vehicle.FindAgreementOrNull(rejected)!.Status);
        Assert.DoesNotContain(harness.Store.AuditEntries, e => e.TargetResourceId == rejected && e.Action == VehicleAuditAction.AgreementTerminated);

        // Nothing is audited twice.
        Assert.Equal(harness.Store.AuditEntries.Count, harness.Store.AuditEntries.Select(e => (e.Action, e.TargetResourceId)).Distinct().Count());
    }

    [Fact]
    public async Task Other_status_changes_and_refused_decommissions_terminate_and_audit_no_agreement()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var active = await ActiveAsync(harness, vehicle);
        var before = harness.Store.AuditEntries.Count;

        Assert.True((await harness.Commands().ChangeStatusAsync(vehicle.Id, "INACTIVE", None)).IsSuccess);
        Assert.Equal(VehicleAuditAction.VehicleStatusChanged, Assert.Single(harness.Store.AuditEntries.Skip(before)).Action);
        Assert.Equal(AgreementStatus.Active, vehicle.FindAgreementOrNull(active)!.Status);

        // Refused before any change: nothing is written or saved.
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Manager));
        before = harness.Store.AuditEntries.Count;
        var saves = harness.Store.SaveCount;
        Assert.Equal("Vehicle.Forbidden", (await harness.Commands().ChangeStatusAsync(vehicle.Id, "DECOMMISSIONED", None)).Error!.Code);
        Assert.Equal((before, saves), (harness.Store.AuditEntries.Count, harness.Store.SaveCount));
        Assert.Equal(AgreementStatus.Active, vehicle.FindAgreementOrNull(active)!.Status);
    }

    [Fact]
    public async Task A_failed_commit_of_a_decommission_is_reported_and_staged_everything_in_that_one_commit()
    {
        var (harness, owner, vehicle) = await OwnedVehicleAsync();
        var first = await ActiveAsync(harness, vehicle);
        var second = await CreateAsync(harness, vehicle);
        var before = harness.Store.AuditEntries.Count;
        var saves = harness.Store.SaveCount;
        harness.Store.PlanSaveOutcome(SaveOutcome.ConcurrencyConflict);

        var result = await harness.Commands().ChangeStatusAsync(vehicle.Id, "DECOMMISSIONED", None);

        // The status change and both termination entries went to the single commit that failed. The rollback of that
        // commit on SQL Server is covered by AgreementTerminationAuditApiTests.
        Assert.Equal("Vehicle.ConcurrentModification", result.Error!.Code);
        Assert.Equal(saves + 1, harness.Store.SaveCount);
        var staged = harness.Store.AuditEntries.Skip(before).ToList();
        Assert.Equal(3, staged.Count);
        var statusChanged = Assert.Single(staged, e => e.Action == VehicleAuditAction.VehicleStatusChanged);
        Assert.Equal((vehicle.Id, owner, (Guid?)vehicle.Id, "DECOMMISSIONED", harness.Clock.UtcNow), (statusChanged.VehicleId, statusChanged.ActorUserId, statusChanged.TargetResourceId, statusChanged.Details, statusChanged.OccurredAt));

        // One termination entry per agreement, found by its id: the entries share a timestamp and agreement ids are
        // version 7 GUIDs created within the same millisecond, so neither gives them a meaningful order.
        Assert.Equal(2, staged.Count(e => e.Action == VehicleAuditAction.AgreementTerminated));
        foreach (var agreementId in new[] { first, second })
        {
            var entry = Assert.Single(staged, e => e.Action == VehicleAuditAction.AgreementTerminated && e.TargetResourceId == agreementId);
            Assert.Equal((vehicle.Id, owner, harness.Clock.UtcNow, "Vehicle decommissioned."), (entry.VehicleId, entry.ActorUserId, entry.OccurredAt, entry.Details));
            var agreement = vehicle.FindAgreementOrNull(agreementId)!;
            Assert.Equal((AgreementStatus.Terminated, entry.OccurredAt, owner, entry.Details), (agreement.Status, agreement.TerminatedAt!.Value, agreement.TerminatedByUserId!.Value, agreement.TerminationReason));
        }
    }

    [Fact]
    public void Change_status_returns_exactly_the_agreements_it_terminated()
    {
        var vehicle = Owned();
        var carrier = PartyReference.Organization(Guid.CreateVersion7());
        var draft = vehicle.CreateOperatingAgreement(carrier, AgreementType.ServiceContract, Today, null, null, OwnerUser, Now);
        var lapsing = vehicle.CreateOperatingAgreement(carrier, AgreementType.ServiceContract, Today, Today.AddDays(5), null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(lapsing.Id, Now);
        vehicle.VerifyOperatingAgreement(lapsing.Id, PlatformOperator, Now);

        Assert.Empty(vehicle.ChangeStatus(VehicleStatus.Inactive, OwnerUser, Now));

        var terminated = vehicle.ChangeStatus(VehicleStatus.Decommissioned, OwnerUser, Now.AddDays(6));

        Assert.Same(draft, Assert.Single(terminated));
        Assert.Equal(AgreementStatus.Expired, lapsing.Status);
    }

    private static async Task<(VehiclesTestHarness Harness, Guid Owner, Vehicle Vehicle)> OwnedVehicleAsync()
    {
        var harness = new VehiclesTestHarness();
        var owner = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        return (harness, owner, vehicle);
    }

    /// <summary>A non-exclusive service contract starting today, as a draft, so any number coexist.</summary>
    private static async Task<Guid> CreateAsync(VehiclesTestHarness harness, Vehicle vehicle, DateOnly? endDate = null)
    {
        var created = await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", harness.NewUser(), null, Today, endDate, null), None);
        Assert.True(created.IsSuccess, created.Error?.Code);
        return created.Value.Id;
    }

    private static async Task<Guid> PendingAsync(VehiclesTestHarness harness, Vehicle vehicle, DateOnly? endDate = null)
    {
        var agreementId = await CreateAsync(harness, vehicle, endDate);
        Assert.True((await harness.Agreements().SubmitAsync(vehicle.Id, agreementId, None)).IsSuccess);
        return agreementId;
    }

    private static async Task<Guid> ActiveAsync(VehiclesTestHarness harness, Vehicle vehicle, DateOnly? endDate = null)
    {
        var agreementId = await PendingAsync(harness, vehicle, endDate);
        var verified = await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicle.Id, agreementId, None));
        Assert.True(verified.IsSuccess, verified.Error?.Code);
        return agreementId;
    }
}
