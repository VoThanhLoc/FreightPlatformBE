using BuildingBlocks.Application.Results;
using Organizations.Contracts;
using Vehicles.Application.Agreements;
using Vehicles.Application.Common;
using Vehicles.Domain.Vehicles;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// The actor ids of <see cref="AgreementDto"/>, read from the agreement's own columns: <c>CreatedByUserId</c> (who created
/// the draft), <c>TerminatedByUserId</c> (who terminated it, also by decommissioning the vehicle; never set by expiry) and
/// the unchanged <c>VerifiedByUserId</c> (the reviewer, whether verified or rejected).
/// </summary>
public sealed class AgreementActorFieldsTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task The_creator_is_reported_in_every_response_and_a_draft_has_no_termination_actor()
    {
        var (harness, vehicle, creator, _) = await OrganizationVehicleAsync();

        var created = Ok(await harness.Agreements().CreateAsync(Contract(vehicle.Id, harness.NewUser()), None));
        Assert.Equal((creator, (Guid?)null, (Guid?)null), (created.CreatedByUserId, created.TerminatedByUserId, created.VerifiedByUserId));
        Assert.Equal(vehicle.FindAgreementOrNull(created.Id)!.CreatedByUserId, created.CreatedByUserId);

        var submitted = Ok(await harness.Agreements().SubmitAsync(vehicle.Id, created.Id, None));
        Assert.Equal((creator, (Guid?)null), (submitted.CreatedByUserId, submitted.TerminatedByUserId));
        Assert.Equal(creator, Ok(await harness.Agreements().GetAsync(vehicle.Id, created.Id, None)).CreatedByUserId);
        Assert.Equal(creator, Single(Ok(await harness.Agreements().ListForVehicleAsync(vehicle.Id, null, 1, 100, None)), created.Id).CreatedByUserId);

        var (queued, detail) = await harness.AsPlatformOperatorAsync(async () => (
            Ok(await harness.Verification().ListPendingAgreementsAsync(1, 100, None)).Items.Single(i => i.Item.Id == created.Id),
            Ok(await harness.Verification().GetAgreementForReviewAsync(vehicle.Id, created.Id, None))));
        Assert.Equal((creator, (Guid?)null), (queued.Item.CreatedByUserId, queued.Item.TerminatedByUserId));
        Assert.Equal(queued, detail);
    }

    [Fact]
    public async Task A_manual_termination_reports_the_user_who_terminated_not_the_creator()
    {
        var (harness, vehicle, creator, organization) = await OrganizationVehicleAsync();
        var agreement = Ok(await harness.Agreements().CreateAsync(Contract(vehicle.Id, harness.NewUser()), None));
        var terminator = harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Admin));

        var terminated = Ok(await harness.Agreements().TerminateAsync(vehicle.Id, agreement.Id, "Not needed.", None));

        Assert.Equal(("TERMINATED", creator, (Guid?)terminator), (terminated.Status, terminated.CreatedByUserId, terminated.TerminatedByUserId));
        Assert.Equal(terminator, Ok(await harness.Agreements().GetAsync(vehicle.Id, agreement.Id, None)).TerminatedByUserId);
        Assert.Equal(vehicle.FindAgreementOrNull(agreement.Id)!.TerminatedByUserId, terminated.TerminatedByUserId);
    }

    [Fact]
    public async Task A_termination_by_decommissioning_reports_the_user_who_changed_the_vehicle_status()
    {
        var (harness, vehicle, creator, organization) = await OrganizationVehicleAsync();
        var draft = Ok(await harness.Agreements().CreateAsync(Contract(vehicle.Id, harness.NewUser()), None)).Id;
        var active = await ActiveAsync(harness, vehicle.Id);
        var decommissioner = harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Admin));

        Assert.True((await harness.Commands().ChangeStatusAsync(vehicle.Id, "DECOMMISSIONED", None)).IsSuccess);

        harness.SignIn(creator);
        foreach (var id in new[] { draft, active })
        {
            var agreement = Ok(await harness.Agreements().GetAsync(vehicle.Id, id, None));
            Assert.Equal(("TERMINATED", "Vehicle decommissioned.", creator, (Guid?)decommissioner), (agreement.Status, agreement.TerminationReason, agreement.CreatedByUserId, agreement.TerminatedByUserId));
        }
    }

    [Fact]
    public async Task An_expired_agreement_has_no_termination_actor_before_or_after_its_expiry_is_stored()
    {
        var (harness, vehicle, _, _) = await OrganizationVehicleAsync();
        var lapsing = await ActiveAsync(harness, vehicle.Id, Today.AddDays(5));
        harness.Clock.UtcNow = Now.AddDays(10);

        var reported = Ok(await harness.Agreements().GetAsync(vehicle.Id, lapsing, None));
        Assert.Equal(("EXPIRED", (Guid?)null), (reported.Status, reported.TerminatedByUserId));

        // Any change of the vehicle stores the expiry; still no termination actor.
        Assert.True((await harness.Commands().ChangeStatusAsync(vehicle.Id, "INACTIVE", None)).IsSuccess);
        var stored = Ok(await harness.Agreements().GetAsync(vehicle.Id, lapsing, None));
        Assert.Equal(("EXPIRED", (Guid?)null, (DateTimeOffset?)null), (stored.Status, stored.TerminatedByUserId, stored.TerminatedAt));
    }

    [Fact]
    public async Task The_reviewer_is_reported_in_verified_by_user_id_for_both_verification_and_rejection()
    {
        var (harness, vehicle, creator, _) = await OrganizationVehicleAsync();
        var toVerify = await PendingAsync(harness, vehicle.Id);
        var toReject = await PendingAsync(harness, vehicle.Id);

        var (verifier, verified) = await harness.AsPlatformOperatorAsync(async () =>
            (harness.CurrentUser.UserId!.Value, Ok(await harness.Verification().VerifyAgreementAsync(vehicle.Id, toVerify, None))));
        var (rejecter, rejected) = await harness.AsPlatformOperatorAsync(async () =>
            (harness.CurrentUser.UserId!.Value, Ok(await harness.Verification().RejectAgreementAsync(vehicle.Id, toReject, "Missing contract.", None))));

        Assert.Equal(("ACTIVE", (Guid?)verifier, creator, (Guid?)null), (verified.Status, verified.VerifiedByUserId, verified.CreatedByUserId, verified.TerminatedByUserId));
        Assert.Equal(("REJECTED", (Guid?)rejecter, creator, (Guid?)null), (rejected.Status, rejected.VerifiedByUserId, rejected.CreatedByUserId, rejected.TerminatedByUserId));
        Assert.Equal(rejecter, Ok(await harness.Agreements().GetAsync(vehicle.Id, toReject, None)).VerifiedByUserId);
    }

    /// <summary>A verified vehicle of an organization; its owner member (the creator of every agreement here) stays signed in.</summary>
    private static async Task<(VehiclesTestHarness Harness, Vehicle Vehicle, Guid Creator, Guid Organization)> OrganizationVehicleAsync()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        var creator = harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        return (harness, vehicle, creator, organization);
    }

    /// <summary>A non-exclusive service contract to a new user, so any number coexist.</summary>
    private static CreateAgreementCommand Contract(Guid vehicleId, Guid operatorUser, DateOnly? end = null) =>
        new(vehicleId, "SERVICE_CONTRACT", "USER", operatorUser, null, Today, end, null);

    private static async Task<Guid> PendingAsync(VehiclesTestHarness harness, Guid vehicleId, DateOnly? end = null)
    {
        var id = Ok(await harness.Agreements().CreateAsync(Contract(vehicleId, harness.NewUser(), end), None)).Id;
        Ok(await harness.Agreements().SubmitAsync(vehicleId, id, None));
        return id;
    }

    private static async Task<Guid> ActiveAsync(VehiclesTestHarness harness, Guid vehicleId, DateOnly? end = null)
    {
        var id = await PendingAsync(harness, vehicleId, end);
        Ok(await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicleId, id, None)));
        return id;
    }

    private static AgreementDto Single(PagedResult<AgreementDto> page, Guid id) => page.Items.Single(a => a.Id == id);

    private static T Ok<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.Error?.Code);
        return result.Value;
    }
}
