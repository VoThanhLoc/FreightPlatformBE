using BuildingBlocks.Domain;
using Organizations.Contracts;
using Vehicles.Application.Agreements;
using Vehicles.Application.Ownerships;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// <c>AgreementDto.CanTerminate</c> through the use cases: every response carrying an agreement reports, for the caller,
/// exactly what the terminate use case then does, and the terminate use case still refuses whatever the flag says.
/// </summary>
public sealed class CanTerminateTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    public static TheoryData<string, bool, string?> Callers() => new()
    {
        { "personal-owner", true, null },
        { "personal-operator", true, null },
        { "org-owner", true, null },
        { "org-admin", true, null },
        { "org-manager", false, "Vehicle.Forbidden" },
        { "org-dispatcher", false, "Vehicle.Forbidden" },
        { "org-accountant", false, "Vehicle.Forbidden" },
        { "org-driver", false, "Vehicle.Forbidden" },
        { "org-member", false, "Vehicle.Forbidden" },
        { "org-owner-suspended", false, "Vehicle.PartyNotActive" },
        { "operator-admin", true, null },
        { "operator-owner", true, null },
        { "operator-dispatcher", false, "Vehicle.Forbidden" },
        { "operator-driver", false, "Vehicle.Forbidden" },
        { "operator-admin-suspended", false, "Vehicle.PartyNotActive" },
        { "operator-admin-closed", false, "Vehicle.PartyNotActive" },
    };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Every_response_reports_what_terminate_then_does(string scenario, bool expected, string? refusal)
    {
        var (harness, vehicleId, agreementId) = await ScenarioAsync(scenario);

        var reported = await ReportedAsync(harness, vehicleId, agreementId);
        Assert.True(!expected || reported.Count >= 2, $"An authorized caller reads the agreement in several responses; got {reported.Count}.");
        Assert.All(reported, r => Assert.True(r.Dto.CanTerminate == expected, $"{r.Source}: {r.Dto.CanTerminate}"));

        // Terminate is still authoritative: a request sent although CanTerminate is false is refused.
        var terminated = await harness.Agreements().TerminateAsync(vehicleId, agreementId, "Ended.", None);
        Assert.Equal(expected, terminated.IsSuccess);
        Assert.Equal(refusal, terminated.Error?.Code);
        if (expected)
        {
            Assert.False(terminated.Value.CanTerminate);
            Assert.Equal("TERMINATED", terminated.Value.Status);
        }
    }

    [Fact]
    public async Task Create_and_submit_responses_and_each_open_status_allow_the_manager_to_terminate()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var operatorUser = harness.NewUser();

        var draft = await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", operatorUser, null, Today, Today.AddDays(5), null), None);
        Assert.Equal(("DRAFT", true), (draft.Value.Status, draft.Value.CanTerminate));

        var pending = await harness.Agreements().SubmitAsync(vehicle.Id, draft.Value.Id, None);
        Assert.Equal(("PENDING_VERIFICATION", true), (pending.Value.Status, pending.Value.CanTerminate));

        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicle.Id, draft.Value.Id, None));
        var active = await harness.Agreements().GetAsync(vehicle.Id, draft.Value.Id, None);
        Assert.Equal(("ACTIVE", true), (active.Value.Status, active.Value.CanTerminate));

        // Past its end date: EXPIRED as of today, not terminable, and terminate refuses it.
        harness.Clock.UtcNow = Now.AddDays(6);
        var expired = await harness.Agreements().GetAsync(vehicle.Id, draft.Value.Id, None);
        Assert.Equal(("EXPIRED", false), (expired.Value.Status, expired.Value.CanTerminate));
        var refused = await Assert.ThrowsAsync<DomainException>(() => harness.Agreements().TerminateAsync(vehicle.Id, draft.Value.Id, null, None));
        Assert.Equal("Agreement.NotTerminable", refused.Code);
    }

    [Fact]
    public async Task Rejected_agreements_cannot_be_terminated_and_the_review_responses_grant_the_reviewer_nothing()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var agreement = (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", harness.NewUser(), null, Today, null, null), None)).Value;
        await harness.Agreements().SubmitAsync(vehicle.Id, agreement.Id, None);

        // A platform reviewer is no party: the queue and the review response report false, for an open agreement too.
        var queued = await harness.AsPlatformOperatorAsync(() => harness.Verification().ListPendingAgreementsAsync(null, null, None));
        Assert.False(Assert.Single(queued.Value.Items).Item.CanTerminate);
        var rejected = await harness.AsPlatformOperatorAsync(() => harness.Verification().RejectAgreementAsync(vehicle.Id, agreement.Id, "Missing contract.", None));
        Assert.Equal(("REJECTED", false), (rejected.Value.Status, rejected.Value.CanTerminate));

        var asOwner = await harness.Agreements().GetAsync(vehicle.Id, agreement.Id, None);
        Assert.Equal(("REJECTED", false), (asOwner.Value.Status, asOwner.Value.CanTerminate));
        var refused = await Assert.ThrowsAsync<DomainException>(() => harness.Agreements().TerminateAsync(vehicle.Id, agreement.Id, null, None));
        Assert.Equal("Agreement.NotTerminable", refused.Code);
    }

    [Fact]
    public async Task A_decommissioned_vehicle_reports_no_terminable_agreement_and_refuses_termination()
    {
        var (harness, vehicleId, agreementId) = await ScenarioAsync("org-owner");

        var decommissioned = await harness.Commands().ChangeStatusAsync(vehicleId, "DECOMMISSIONED", None);
        Assert.True(decommissioned.IsSuccess, decommissioned.Error?.Code);

        var reported = await ReportedAsync(harness, vehicleId, agreementId);
        Assert.NotEmpty(reported);
        Assert.All(reported, r => Assert.False(r.Dto.CanTerminate, r.Source));
        var refused = await Assert.ThrowsAsync<DomainException>(() => harness.Agreements().TerminateAsync(vehicleId, agreementId, null, None));
        Assert.Equal("Vehicle.Decommissioned", refused.Code);
    }

    [Fact]
    public async Task After_a_transfer_the_previous_owner_has_no_vehicle_access_but_may_still_terminate_its_agreement()
    {
        var harness = new VehiclesTestHarness();
        var seller = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var operatorUser = harness.NewUser();
        var lease = (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "LEASE", "USER", operatorUser, null, Today.AddDays(-30), null, null), None)).Value;
        await harness.Agreements().SubmitAsync(vehicle.Id, lease.Id, None);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicle.Id, lease.Id, None));

        var buyer = harness.NewUser();
        var transfer = await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", buyer, null, Today, null), None);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyOwnershipAsync(vehicle.Id, transfer.Value.Id, None));

        // The seller lost the vehicle...
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);

        // ...but is still the agreement's owner party: every response it can read says it may terminate.
        var reported = await ReportedAsync(harness, vehicle.Id, lease.Id);
        Assert.Contains(reported, r => r.Source == "list-mine");
        Assert.All(reported, r => Assert.True(r.Dto.CanTerminate, r.Source));

        // The buyer (new managing party) and the operator see it as terminable too.
        harness.SignIn(buyer);
        Assert.True((await harness.Agreements().GetAsync(vehicle.Id, lease.Id, None)).Value.CanTerminate);
        harness.SignIn(operatorUser);
        Assert.True((await harness.Agreements().GetAsync(vehicle.Id, lease.Id, None)).Value.CanTerminate);

        harness.SignIn(seller);
        Assert.True((await harness.Agreements().TerminateAsync(vehicle.Id, lease.Id, "Vehicle sold.", None)).IsSuccess);
    }

    /// <summary>Every read the caller can make that returns the agreement: detail, the vehicle's list and the cross-vehicle list.</summary>
    private static async Task<List<(string Source, AgreementDto Dto)>> ReportedAsync(VehiclesTestHarness harness, Guid vehicleId, Guid agreementId)
    {
        var reported = new List<(string, AgreementDto)>();
        if (await harness.Agreements().GetAsync(vehicleId, agreementId, None) is { IsSuccess: true } detail)
        {
            reported.Add(("detail", detail.Value));
        }

        if (await harness.Agreements().ListForVehicleAsync(vehicleId, null, null, null, None) is { IsSuccess: true } list)
        {
            reported.AddRange(list.Value.Items.Where(a => a.Id == agreementId).Select(a => ("list-vehicle", a)));
        }

        var mine = await harness.Agreements().ListMineAsync(null, null, null, null, None);
        reported.AddRange(mine.Value.Items.Where(a => a.Id == agreementId).Select(a => ("list-mine", a)));
        return reported;
    }

    /// <summary>A verified vehicle with an active agreement, and the scenario's caller signed in.</summary>
    private static async Task<(VehiclesTestHarness Harness, Guid VehicleId, Guid AgreementId)> ScenarioAsync(string scenario)
    {
        var harness = new VehiclesTestHarness();
        if (scenario.StartsWith("personal", StringComparison.Ordinal))
        {
            harness.SignInNewUser();
            var personal = await harness.RegisterAsync();
            await harness.VerifyPendingOwnershipAsync(personal);
            var operatorUser = harness.NewUser();
            var lease = await ActiveAsync(harness, personal.Id, new CreateAgreementCommand(personal.Id, "LEASE", "USER", operatorUser, null, Today, null, null));
            if (scenario == "personal-operator")
            {
                harness.SignIn(operatorUser);
            }

            return (harness, personal.Id, lease);
        }

        var organization = harness.NewOrganization();
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var carrier = harness.NewOrganization();
        var agreementId = await ActiveAsync(harness, vehicle.Id, new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "ORGANIZATION", null, carrier, Today, null, null));

        switch (scenario)
        {
            case "org-owner":
                break;
            case "org-admin":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Admin));
                break;
            case "org-manager":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Manager));
                break;
            case "org-dispatcher":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Dispatcher));
                break;
            case "org-accountant":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Accountant));
                break;
            case "org-driver":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Driver));
                break;
            case "org-member":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Member));
                break;
            case "org-owner-suspended":
                harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Suspended);
                break;
            case "operator-admin":
                harness.SignIn(harness.NewMember(carrier, OrganizationRoleCodes.Admin));
                break;
            case "operator-owner":
                harness.SignIn(harness.NewMember(carrier, OrganizationRoleCodes.Owner));
                break;
            case "operator-dispatcher":
                harness.SignIn(harness.NewMember(carrier, OrganizationRoleCodes.Dispatcher));
                break;
            case "operator-driver":
                harness.SignIn(harness.NewMember(carrier, OrganizationRoleCodes.Driver));
                break;
            case "operator-admin-suspended":
                harness.SignIn(harness.NewMember(carrier, OrganizationRoleCodes.Admin));
                harness.SetOrganizationStatus(carrier, OrganizationStatusCodes.Suspended);
                break;
            case "operator-admin-closed":
                harness.SignIn(harness.NewMember(carrier, OrganizationRoleCodes.Admin));
                harness.SetOrganizationStatus(carrier, OrganizationStatusCodes.Closed);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
        }

        return (harness, vehicle.Id, agreementId);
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
