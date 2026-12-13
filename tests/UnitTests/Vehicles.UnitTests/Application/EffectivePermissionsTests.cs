using BuildingBlocks.Application.Results;
using BuildingBlocks.Domain;
using Organizations.Contracts;
using Vehicles.Application.Access;
using Vehicles.Application.Agreements;
using Vehicles.Application.Ownerships;
using Vehicles.Application.Vehicles;
using Vehicles.Domain.Common;
using Vehicles.UnitTests.Support;
using static Vehicles.Application.Access.VehiclePermissions;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// <c>VehicleDto.Permissions</c>: the caller's effective vehicle-wide permissions, and their parity with the checks the use
/// cases actually run.
/// </summary>
public sealed class EffectivePermissionsTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly string[] Reads = [VehicleRead, DocumentRead, AgreementRead];

    private static readonly string[] ManagerRole = [VehicleRead, VehicleManage, DocumentRead, AgreementRead];

    private static readonly string[] ReadOnlyRole = [VehicleRead, AgreementRead];

    [Fact]
    public void Read_and_manage_permissions_partition_the_catalogue()
    {
        Assert.Equal(All.Order(), ReadPermissions.Concat(ManagePermissions).Order());
        Assert.Empty(ReadPermissions.Intersect(ManagePermissions));
    }

    [Fact]
    public void An_unrelated_caller_has_no_permissions()
    {
        var vehicle = Owned();
        var stranger = new VehicleCaller(Guid.CreateVersion7(), [new PartyGrant(PartyReference.User(Guid.CreateVersion7()), VehicleRolePolicy.Individual, IsActive: true)]);

        var access = VehicleAccess.Evaluate(vehicle, stranger, Today);

        Assert.False(access.IsRelated);
        Assert.Empty(access.EffectivePermissions());
    }

    [Fact]
    public void An_inactive_managing_party_keeps_read_permissions_only()
    {
        var organization = PartyReference.Organization(Guid.CreateVersion7());
        var vehicle = Owned(organization);
        var caller = new VehicleCaller(Guid.CreateVersion7(), [new PartyGrant(organization, VehicleRolePolicy.Individual, IsActive: false)]);

        Assert.Equal<string>(Reads, VehicleAccess.Evaluate(vehicle, caller, Today).EffectivePermissions());
    }

    [Fact]
    public async Task A_personal_vehicle_grants_its_owner_every_permission_while_pending_and_after_verification()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();

        var registered = await harness.Register().HandleAsync(new RegisterVehicleCommand("51C12345", VehiclesTestHarness.Spec(), "USER", null, Today.AddYears(-1)), None);
        Assert.Equal<string>(All, registered.Value.Permissions);
        Assert.Equal("MANAGER", registered.Value.Relation);

        var vehicle = harness.Store.Vehicles.Single();
        Assert.Equal<string>(All, (await Get(harness, vehicle.Id)).Permissions);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        Assert.Equal<string>(All, (await Get(harness, vehicle.Id)).Permissions);
    }

    [Fact]
    public async Task A_pending_registration_claimant_holds_management_permissions_but_the_domain_still_requires_verification()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Admin));
        var vehicle = await harness.RegisterAsync(organization);

        var dto = await Get(harness, vehicle.Id);
        Assert.Equal("PENDING_VERIFICATION", dto.OwnershipStatus);
        Assert.Equal<string>(All, dto.Permissions);

        // Authorized, so the refusal is a domain rule (422), not a 403.
        var refused = await Assert.ThrowsAsync<DomainException>(() => harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "OWNER_OPERATED", null, null, null, Today, null, null), None));
        Assert.Equal("Agreement.OwnershipNotVerified", refused.Code);
        Assert.True((await harness.Commands().UpdateAsync(new UpdateVehicleCommand(vehicle.Id, VehiclesTestHarness.Spec(payload: 7_500m)), None)).IsSuccess);
    }

    [Theory]
    [InlineData(OrganizationRoleCodes.Owner)]
    [InlineData(OrganizationRoleCodes.Admin)]
    [InlineData(OrganizationRoleCodes.Manager)]
    [InlineData(OrganizationRoleCodes.Dispatcher)]
    [InlineData(OrganizationRoleCodes.Accountant)]
    public async Task Each_organization_role_receives_its_vehicle_permissions(string role)
    {
        var (harness, vehicle, organization, _) = await OrganizationVehicleAsync();
        harness.SignIn(harness.NewMember(organization, role));

        var dto = await Get(harness, vehicle);

        Assert.Equal("MANAGER", dto.Relation);
        Assert.Equal<string>(ExpectedForRole(role), dto.Permissions);
    }

    [Theory]
    [InlineData(OrganizationRoleCodes.Driver)]
    [InlineData(OrganizationRoleCodes.Member)]
    public async Task Roles_without_vehicle_read_never_receive_a_vehicle_dto(string role)
    {
        var (harness, vehicle, organization, _) = await OrganizationVehicleAsync();
        harness.SignIn(harness.NewMember(organization, role));

        Assert.Equal("Vehicle.Forbidden", (await harness.Queries().GetAsync(vehicle, None)).Error!.Code);
    }

    [Theory]
    [InlineData(OrganizationStatusCodes.Suspended)]
    [InlineData(OrganizationStatusCodes.Closed)]
    public async Task An_inactive_organization_keeps_read_permissions_and_loses_change_permissions(string status)
    {
        var (harness, vehicle, organization, owner) = await OrganizationVehicleAsync();
        var manager = harness.NewMember(organization, OrganizationRoleCodes.Manager);
        harness.SetOrganizationStatus(organization, status);

        harness.SignIn(owner);
        Assert.Equal<string>(Reads, (await Get(harness, vehicle)).Permissions);
        Assert.Equal("Vehicle.PartyNotActive", (await harness.Commands().UpdateAsync(new UpdateVehicleCommand(vehicle, VehiclesTestHarness.Spec()), None)).Error!.Code);

        harness.SignIn(manager);
        Assert.Equal<string>(Reads, (await Get(harness, vehicle)).Permissions);
    }

    [Fact]
    public async Task An_active_operator_receives_read_permissions_only_and_terminates_its_agreement_per_agreement()
    {
        var (harness, vehicle, _, owner) = await OrganizationVehicleAsync();
        var carrier = harness.NewOrganization();
        var carrierAdmin = harness.NewMember(carrier, OrganizationRoleCodes.Admin);
        var dispatcher = harness.NewMember(carrier, OrganizationRoleCodes.Dispatcher);
        var agreement = await GrantAgreementAsync(harness, vehicle, owner, carrier);

        harness.SignIn(dispatcher);
        var dispatcherView = await Get(harness, vehicle);
        Assert.Equal("OPERATOR", dispatcherView.Relation);
        Assert.Equal<string>(ReadOnlyRole, dispatcherView.Permissions);

        // The carrier ADMIN holds AGREEMENT.MANAGE in its own organization, but it is never vehicle-wide for an operator.
        harness.SignIn(carrierAdmin);
        var adminView = await Get(harness, vehicle);
        Assert.Equal<string>(Reads, adminView.Permissions);
        Assert.DoesNotContain(AgreementManage, adminView.Permissions);
        Assert.Equal("Vehicle.Forbidden", (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle, "SERVICE_CONTRACT", "USER", harness.NewUser(), null, Today, null, null), None)).Error!.Code);

        // Terminating its own agreement is authorized per agreement, independently of the vehicle-wide list.
        Assert.True((await harness.Agreements().TerminateAsync(vehicle, agreement, "Contract ended.", None)).IsSuccess);
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle, None)).Error!.Code);
    }

    [Fact]
    public async Task A_caller_who_is_both_manager_and_operator_gets_the_union_with_changes_only_through_the_managing_party()
    {
        var (harness, vehicle, organization, owner) = await OrganizationVehicleAsync();
        var carrier = harness.NewOrganization();
        var user = harness.NewMember(organization, OrganizationRoleCodes.Dispatcher);
        harness.Organizations.Memberships[(carrier, user)] = [OrganizationRoleCodes.Owner];
        await GrantAgreementAsync(harness, vehicle, owner, carrier);

        harness.SignIn(user);
        var dispatcherAndOperator = await Get(harness, vehicle);
        Assert.Equal("MANAGER", dispatcherAndOperator.Relation);
        Assert.Equal<string>(Reads, dispatcherAndOperator.Permissions);

        harness.Organizations.Memberships[(organization, user)] = [OrganizationRoleCodes.Manager];
        Assert.Equal<string>(ManagerRole, (await Get(harness, vehicle)).Permissions);

        harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Suspended);
        Assert.Equal<string>(Reads, (await Get(harness, vehicle)).Permissions);
    }

    [Fact]
    public async Task Ownership_transfer_moves_permissions_only_when_verified()
    {
        var harness = new VehiclesTestHarness();
        var seller = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var buyer = harness.NewUser();
        var operatorUser = harness.NewUser();
        await GrantAgreementAsync(harness, vehicle.Id, seller, operatorUser: operatorUser);

        var transfer = await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", buyer, null, Today, null), None);
        Assert.True(transfer.IsSuccess, transfer.Error?.Code);

        // Pending transfer: the claimant has no access yet, the seller keeps every permission.
        harness.SignIn(buyer);
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);
        harness.SignIn(seller);
        Assert.Equal<string>(All, (await Get(harness, vehicle.Id)).Permissions);

        Assert.True((await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyOwnershipAsync(vehicle.Id, transfer.Value.Id, None))).IsSuccess);

        harness.SignIn(buyer);
        var buyerView = await Get(harness, vehicle.Id);
        Assert.Equal("MANAGER", buyerView.Relation);
        Assert.Equal<string>(All, buyerView.Permissions);

        // The previous owner, and the operator it had granted, lose every permission.
        harness.SignIn(seller);
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);
        harness.SignIn(operatorUser);
        Assert.Equal("Vehicle.NotFound", (await harness.Queries().GetAsync(vehicle.Id, None)).Error!.Code);
    }

    [Fact]
    public async Task A_decommissioned_vehicle_keeps_its_permissions_while_the_domain_refuses_changes()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);

        var decommissioned = await harness.Commands().ChangeStatusAsync(vehicle.Id, "DECOMMISSIONED", None);
        Assert.Equal("DECOMMISSIONED", decommissioned.Value.Status);
        Assert.Equal<string>(All, decommissioned.Value.Permissions);
        Assert.Equal<string>(All, (await Get(harness, vehicle.Id)).Permissions);

        // Authorized (no 403/422 PartyNotActive): the terminal state is a domain rule clients read from `status`.
        var refused = await Assert.ThrowsAsync<DomainException>(() => harness.Commands().UpdateAsync(new UpdateVehicleCommand(vehicle.Id, VehiclesTestHarness.Spec()), None));
        Assert.Equal("Vehicle.Decommissioned", refused.Code);
    }

    [Fact]
    public async Task A_platform_operator_without_a_party_relation_gets_no_vehicle_dto()
    {
        var harness = new VehiclesTestHarness();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();

        // PLATFORM_ADMIN is a global role: it maps to no Vehicles permission and gives no party grant.
        Assert.Empty(VehicleRolePolicy.PermissionsOf(["PLATFORM_ADMIN"]));
        var result = await harness.AsPlatformOperatorAsync(() => harness.Queries().GetAsync(vehicle.Id, None));
        Assert.Equal("Vehicle.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task Mutation_responses_reevaluate_permissions_for_the_caller()
    {
        var (harness, vehicle, organization, _) = await OrganizationVehicleAsync();
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Manager));

        var updated = await harness.Commands().UpdateAsync(new UpdateVehicleCommand(vehicle, VehiclesTestHarness.Spec(payload: 7_000m)), None);
        Assert.Equal<string>(ManagerRole, updated.Value.Permissions);
        var inactive = await harness.Commands().ChangeStatusAsync(vehicle, "INACTIVE", None);
        Assert.Equal<string>(ManagerRole, inactive.Value.Permissions);
        Assert.Equal("MANAGER", inactive.Value.Relation);
    }

    public static TheoryData<string> ParityScenarios() =>
    [
        "personal", "org-owner", "org-admin", "org-manager", "org-dispatcher", "org-accountant",
        "org-owner-suspended", "org-manager-closed", "operator-admin", "operator-dispatcher", "manager-and-operator-owner",
    ];

    /// <summary>
    /// On a verified vehicle with a valid request for every operation, a listed permission means the use case authorizes
    /// the caller, and a missing one means it refuses with 403 or 422 <c>PartyNotActive</c>, never with another error.
    /// </summary>
    [Theory]
    [MemberData(nameof(ParityScenarios))]
    public async Task Listed_permissions_match_the_authorization_the_use_cases_enforce(string scenario)
    {
        var (harness, vehicle) = await ParityScenarioAsync(scenario);
        var permissions = (await Get(harness, vehicle)).Permissions;

        // Ordered so that no operation invalidates a later baseline (the transfer leaves a pending claim, so it runs last).
        var checks = new (string Permission, Func<Task<Error?>> Operation)[]
        {
            (VehicleRead, async () => (await harness.Inspections().ListAsync(vehicle, null, null, None)).Error),
            (DocumentRead, async () => (await harness.Documents().ListAsync(vehicle, null, null, null, null, None)).Error),
            (AgreementRead, async () => (await harness.Agreements().ListForVehicleAsync(vehicle, null, null, null, None)).Error),
            (VehicleManage, async () => (await harness.Commands().UpdateAsync(new UpdateVehicleCommand(vehicle, VehiclesTestHarness.Spec(payload: 7_000m)), None)).Error),
            (AgreementManage, async () => (await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle, "SERVICE_CONTRACT", "USER", harness.NewUser(), null, Today, null, null), None)).Error),
            (OwnershipManage, async () => (await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle, "USER", harness.NewUser(), null, Today, null), None)).Error),
        };
        Assert.Equal(All.Order(), checks.Select(c => c.Permission).Order());

        foreach (var (permission, operation) in checks)
        {
            var error = await operation();
            if (permissions.Contains(permission))
            {
                Assert.True(error is null, $"{scenario}: {permission} is listed but the operation failed with {error?.Code}.");
            }
            else
            {
                Assert.True(
                    error?.Code is "Vehicle.Forbidden" or "Vehicle.PartyNotActive",
                    $"{scenario}: {permission} is not listed but the operation returned {error?.Code ?? "success"}.");
            }
        }
    }

    private static string[] ExpectedForRole(string role) => role switch
    {
        OrganizationRoleCodes.Owner or OrganizationRoleCodes.Admin => [.. All],
        OrganizationRoleCodes.Manager => ManagerRole,
        OrganizationRoleCodes.Dispatcher or OrganizationRoleCodes.Accountant => ReadOnlyRole,
        _ => [],
    };

    private static async Task<VehicleDto> Get(VehiclesTestHarness harness, Guid vehicleId)
    {
        var result = await harness.Queries().GetAsync(vehicleId, None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        return result.Value;
    }

    /// <summary>A vehicle owned (verified) by a new active organization; returns the organization's OWNER user.</summary>
    private static async Task<(VehiclesTestHarness Harness, Guid VehicleId, Guid OrganizationId, Guid OwnerUserId)> OrganizationVehicleAsync()
    {
        var harness = new VehiclesTestHarness();
        var organization = harness.NewOrganization();
        var owner = harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        return (harness, vehicle.Id, organization, owner);
    }

    /// <summary>An active, verified service contract granted by the owner (signed in as <paramref name="ownerUserId"/>).</summary>
    private static async Task<Guid> GrantAgreementAsync(VehiclesTestHarness harness, Guid vehicleId, Guid ownerUserId, Guid? operatorOrganization = null, Guid? operatorUser = null)
    {
        var previous = harness.CurrentUser.UserId;
        harness.SignIn(ownerUserId);
        var created = await harness.Agreements().CreateAsync(
            new CreateAgreementCommand(vehicleId, "SERVICE_CONTRACT", operatorOrganization is null ? "USER" : "ORGANIZATION", operatorUser, operatorOrganization, Today, null, null),
            None);
        Assert.True(created.IsSuccess, created.Error?.Code);
        Assert.True((await harness.Agreements().SubmitAsync(vehicleId, created.Value.Id, None)).IsSuccess);
        var verified = await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicleId, created.Value.Id, None));
        Assert.True(verified.IsSuccess, verified.Error?.Code);
        harness.CurrentUser.UserId = previous;
        return created.Value.Id;
    }

    private static async Task<(VehiclesTestHarness Harness, Guid VehicleId)> ParityScenarioAsync(string scenario)
    {
        if (scenario == "personal")
        {
            var personal = new VehiclesTestHarness();
            personal.SignInNewUser();
            var own = await personal.RegisterAsync();
            await personal.VerifyPendingOwnershipAsync(own);
            return (personal, own.Id);
        }

        var (harness, vehicle, organization, owner) = await OrganizationVehicleAsync();
        switch (scenario)
        {
            case "org-owner":
                harness.SignIn(owner);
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
            case "org-owner-suspended":
                harness.SignIn(owner);
                harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Suspended);
                break;
            case "org-manager-closed":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Manager));
                harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Closed);
                break;
            case "operator-admin":
            case "operator-dispatcher":
            {
                var carrier = harness.NewOrganization();
                await GrantAgreementAsync(harness, vehicle, owner, carrier);
                harness.SignIn(harness.NewMember(carrier, scenario == "operator-admin" ? OrganizationRoleCodes.Admin : OrganizationRoleCodes.Dispatcher));
                break;
            }

            case "manager-and-operator-owner":
            {
                var carrier = harness.NewOrganization();
                await GrantAgreementAsync(harness, vehicle, owner, carrier);
                var user = harness.NewMember(organization, OrganizationRoleCodes.Manager);
                harness.Organizations.Memberships[(carrier, user)] = [OrganizationRoleCodes.Owner];
                harness.SignIn(user);
                break;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
        }

        return (harness, vehicle);
    }
}
