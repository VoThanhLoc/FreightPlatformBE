using Organizations.Contracts;
using Vehicles.Application.Access;
using Vehicles.Application.Agreements;
using Vehicles.Application.Documents;
using Vehicles.Application.Ownerships;
using Vehicles.Application.Vehicles;
using Vehicles.Domain.Ownerships;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>Resource-level and organization-scoped authorization of the Vehicles use cases.</summary>
public sealed class AuthorizationTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public void The_vehicle_role_matrix_separates_read_from_management()
    {
        Assert.Equal(VehiclePermissions.All.Order(), VehicleRolePolicy.PermissionsOf([OrganizationRoleCodes.Owner]).Order());
        Assert.Equal(VehiclePermissions.All.Order(), VehicleRolePolicy.PermissionsOf([OrganizationRoleCodes.Admin]).Order());
        Assert.DoesNotContain(VehiclePermissions.OwnershipManage, VehicleRolePolicy.PermissionsOf([OrganizationRoleCodes.Manager]));
        Assert.DoesNotContain(VehiclePermissions.AgreementManage, VehicleRolePolicy.PermissionsOf([OrganizationRoleCodes.Manager]));
        Assert.Equal([VehiclePermissions.AgreementRead, VehiclePermissions.VehicleRead], VehicleRolePolicy.PermissionsOf([OrganizationRoleCodes.Dispatcher]).Order());
        Assert.Empty(VehicleRolePolicy.PermissionsOf([OrganizationRoleCodes.Driver, OrganizationRoleCodes.Member]));
        Assert.Empty(VehicleRolePolicy.PermissionsOf(["PLATFORM_ADMIN"]));
        Assert.All(OrganizationRoleCodes.All, role => Assert.True(VehicleRolePolicy.Matrix.ContainsKey(role), role));
    }

    [Fact]
    public async Task An_unrelated_user_gets_404_on_every_vehicle_endpoint()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        harness.SignInNewUser();

        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Commands().UpdateAsync(new UpdateVehicleCommand(vehicle.Id, VehiclesTestHarness.Spec()), None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Commands().ChangeStatusAsync(vehicle.Id, "INACTIVE", None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Ownerships().ListHistoryAsync(vehicle.Id, null, null, None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Ownerships().ClaimAsync(new ClaimOwnershipCommand(vehicle.Id, Today, null), None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Agreements().ListForVehicleAsync(vehicle.Id, null, null, null, None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Documents().ListAsync(vehicle.Id, null, null, null, null, None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Inspections().ListAsync(vehicle.Id, null, null, None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Eligibility().HandleAsync(vehicle.Id, new Vehicles.Contracts.VehicleRequirements(), None)).Error!.Code);
        Assert.Equal(0, (await harness.Queries().ListAsync(null, null, null, null, null, null, None)).Value.TotalCount);
    }

    [Fact]
    public async Task Vehicles_can_be_registered_only_for_oneself_or_an_organization_one_may_manage_ownership_of()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        var stranger = harness.NewOrganization();
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Manager));

        Assert.Equal("Vehicle.OwnerOrganizationNotAllowed", (await Register(harness, organization)).Error!.Code);
        Assert.Equal("Vehicle.OwnerOrganizationNotAllowed", (await Register(harness, stranger)).Error!.Code);
        Assert.Equal("Party.TypeInvalid", (await harness.Register().HandleAsync(new RegisterVehicleCommand("51C12345", VehiclesTestHarness.Spec(), "USER", organization, Today), None)).Error!.Code);

        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Admin));
        var registered = await Register(harness, organization);
        Assert.True(registered.IsSuccess, registered.Error?.Code);
        var claim = Assert.Single(harness.Store.Vehicles.Single().Ownerships);
        Assert.Equal(organization, claim.OwnerOrganizationId);
        Assert.Equal(OwnershipStatus.PendingVerification, claim.Status);
    }

    [Fact]
    public async Task Organization_roles_decide_what_members_can_do_with_the_organization_vehicles()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);
        await harness.VerifyPendingOwnershipAsync(vehicle);

        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Manager));
        Assert.True((await harness.Commands().UpdateAsync(new UpdateVehicleCommand(vehicle.Id, VehiclesTestHarness.Spec(payload: 7_000m)), None)).IsSuccess);
        Assert.Equal("Vehicle.Forbidden", (await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", harness.NewUser(), null, Today, null), None)).Error!.Code);
        Assert.Equal("Vehicle.Forbidden", (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "OWNER_OPERATED", null, null, null, Today, null, null), None)).Error!.Code);
        Assert.Equal("Vehicle.Forbidden", (await harness.Commands().ChangeStatusAsync(vehicle.Id, "DECOMMISSIONED", None)).Error!.Code);

        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Dispatcher));
        Assert.True((await harness.Queries().GetAsync(vehicle.Id, None)).IsSuccess);
        Assert.Equal("Vehicle.Forbidden", (await harness.Commands().UpdateAsync(new UpdateVehicleCommand(vehicle.Id, VehiclesTestHarness.Spec()), None)).Error!.Code);
        Assert.Equal("Vehicle.Forbidden", (await harness.Documents().ListAsync(vehicle.Id, null, null, null, null, None)).Error!.Code);

        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Driver));
        Assert.Equal("Vehicle.Forbidden", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);
        Assert.Equal(0, (await harness.Queries().ListAsync(null, null, null, null, null, null, None)).Value.TotalCount);
    }

    [Fact]
    public async Task A_suspended_organization_vehicles_can_be_read_but_not_changed()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);

        harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Suspended);

        Assert.True((await harness.Queries().GetAsync(vehicle.Id, None)).IsSuccess);
        Assert.Equal("Vehicle.PartyNotActive", (await harness.Commands().UpdateAsync(new UpdateVehicleCommand(vehicle.Id, VehiclesTestHarness.Spec()), None)).Error!.Code);
        Assert.Equal("Vehicle.OwnerOrganizationNotAllowed", (await Register(harness, organization, "30A12345")).Error!.Code);
    }

    [Fact]
    public async Task Members_of_one_organization_cannot_reach_another_organization_vehicles()
    {
        var harness = new VehiclesTestHarness();
        var first = harness.NewOrganization();
        var second = harness.NewOrganization();
        harness.SignIn(harness.NewMember(first, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(first);

        harness.SignIn(harness.NewMember(second, OrganizationRoleCodes.Owner));
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Documents().GetAsync(vehicle.Id, Guid.CreateVersion7(), None)).Error!.Code);
        Assert.Equal(0, (await harness.Queries().ListAsync(null, null, null, null, null, null, None)).Value.TotalCount);
    }

    [Fact]
    public async Task An_operator_reads_the_vehicle_and_its_road_documents_but_cannot_manage_it_or_see_ownership_proof()
    {
        var harness = new VehiclesTestHarness();
        var ownerId = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var registration = await RegisterDocument(harness, vehicle.Id, "VEHICLE_REGISTRATION");
        var proof = await RegisterDocument(harness, vehicle.Id, "OWNERSHIP_PROOF");

        var carrier = harness.NewOrganization();
        var dispatcher = harness.NewMember(carrier, OrganizationRoleCodes.Dispatcher);
        var carrierAdmin = harness.NewMember(carrier, OrganizationRoleCodes.Admin);
        var agreement = (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "LEASE", "ORGANIZATION", null, carrier, Today, null, null), None)).Value;
        Assert.True((await harness.Agreements().SubmitAsync(vehicle.Id, agreement.Id, None)).IsSuccess);

        // Before verification the operator has no access to the vehicle, only to its own agreement.
        harness.SignIn(dispatcher);
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);
        Assert.True((await harness.Agreements().GetAsync(vehicle.Id, agreement.Id, None)).IsSuccess);

        harness.SignIn(ownerId);
        Assert.True((await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicle.Id, agreement.Id, None))).IsSuccess);

        harness.SignIn(dispatcher);
        var read = await harness.Queries().GetAsync(vehicle.Id, None);
        Assert.Equal("OPERATOR", read.Value.Relation);
        Assert.Equal("Vehicle.Forbidden", (await harness.Commands().UpdateAsync(new UpdateVehicleCommand(vehicle.Id, VehiclesTestHarness.Spec()), None)).Error!.Code);
        Assert.Equal("Vehicle.Forbidden", (await harness.Ownerships().ListHistoryAsync(vehicle.Id, null, null, None)).Error!.Code);
        Assert.Equal("Vehicle.Forbidden", (await harness.Documents().ListAsync(vehicle.Id, null, null, null, null, None)).Error!.Code);
        Assert.Equal(1, (await harness.Queries().ListAsync(null, null, null, null, null, null, None)).Value.TotalCount);

        harness.SignIn(carrierAdmin);
        var documents = await harness.Documents().ListAsync(vehicle.Id, null, null, null, null, None);
        Assert.Equal([registration], documents.Value.Items.Select(d => d.Id));
        Assert.Equal("Document.NotFound", (await harness.Documents().GetAsync(vehicle.Id, proof, None)).Error!.Code);
        Assert.Equal("Vehicle.Forbidden", (await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "ORGANIZATION", null, carrier, Today, null), None)).Error!.Code);
        Assert.Equal("Vehicle.Forbidden", (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "ORGANIZATION", null, carrier, Today, null, null), None)).Error!.Code);

        // Either party may end the agreement; the operator loses access with it.
        Assert.True((await harness.Agreements().TerminateAsync(vehicle.Id, agreement.Id, "Fleet reduced.", None)).IsSuccess);
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);
    }

    [Fact]
    public async Task An_agreement_granted_by_a_previous_owner_gives_its_operator_no_access_after_a_transfer()
    {
        var harness = new VehiclesTestHarness();
        var seller = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var operatorUser = harness.NewUser();
        var lease = (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "LEASE", "USER", operatorUser, null, Today.AddDays(-30), null, null), None)).Value;
        await harness.Agreements().SubmitAsync(vehicle.Id, lease.Id, None);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicle.Id, lease.Id, None));

        harness.SignIn(operatorUser);
        Assert.Equal("OPERATOR", (await harness.Queries().GetAsync(vehicle.Id, None)).Value.Relation);

        harness.SignIn(seller);
        var buyer = harness.NewUser();
        var transfer = await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", buyer, null, Today, null), None);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyOwnershipAsync(vehicle.Id, transfer.Value.Id, None));

        // The new owner never granted this lease: its operator loses the vehicle and the vehicle leaves its listing...
        harness.SignIn(operatorUser);
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);
        Assert.Equal("Vehicle.NotFound", (await harness.Documents().ListAsync(vehicle.Id, null, null, null, null, None)).Error!.Code);
        Assert.Equal(0, (await harness.Queries().ListAsync(null, null, null, null, null, null, None)).Value.TotalCount);

        // ...but keeps its own agreement on record and may still end it.
        Assert.True((await harness.Agreements().GetAsync(vehicle.Id, lease.Id, None)).IsSuccess);
        Assert.True((await harness.Agreements().TerminateAsync(vehicle.Id, lease.Id, "Vehicle sold.", None)).IsSuccess);
    }

    [Fact]
    public async Task Platform_admin_style_users_have_no_vehicle_access_without_a_relation()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();

        // Verification is the only privileged path; it does not open the party endpoints.
        var reviewer = harness.SignInNewUser();
        Assert.True((await harness.Verification().VerifyOwnershipAsync(vehicle.Id, vehicle.PendingOwnershipClaim!.Id, None)).IsSuccess);
        Assert.Equal(reviewer, vehicle.VerifiedOwnership!.VerifiedByUserId);
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);
    }

    private static Task<BuildingBlocks.Application.Results.Result<VehicleDto>> Register(VehiclesTestHarness harness, Guid organizationId, string plate = "51C12345") =>
        harness.Register().HandleAsync(new RegisterVehicleCommand(plate, VehiclesTestHarness.Spec(), "ORGANIZATION", organizationId, Today), None);

    private static async Task<Guid> RegisterDocument(VehiclesTestHarness harness, Guid vehicleId, string type)
    {
        var result = await harness.Documents().RegisterAsync(new RegisterVehicleDocumentCommand(vehicleId, type, "scan.pdf", "application/pdf", 2048, null, null), None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal("PENDING_UPLOAD", result.Value.Status);
        return result.Value.Id;
    }
}
