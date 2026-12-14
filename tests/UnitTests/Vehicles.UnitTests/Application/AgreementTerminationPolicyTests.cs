using Organizations.Contracts;
using Vehicles.Application.Access;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.Domain.Vehicles;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// <see cref="AgreementTermination"/>, the single rule behind both the terminate use case and <c>AgreementDto.CanTerminate</c>:
/// which party the caller terminates through, whether that party is active, the vehicle's state and the agreement's status.
/// </summary>
public sealed class AgreementTerminationPolicyTests
{
    private static readonly Guid OwnerOrganization = Guid.CreateVersion7();
    private static readonly Guid CarrierOrganization = Guid.CreateVersion7();
    private static readonly PartyReference Owner = PartyReference.Organization(OwnerOrganization);
    private static readonly PartyReference Carrier = PartyReference.Organization(CarrierOrganization);

    private static readonly IReadOnlySet<string> AdminRole = VehicleRolePolicy.PermissionsOf([OrganizationRoleCodes.Admin]);

    public static TheoryData<string, bool> Parties() => new()
    {
        // Managing party (the verified owner here) with VEHICLES.AGREEMENT.MANAGE.
        { "manager-owner-role", true },
        { "manager-admin-role", true },
        // Operator party with VEHICLES.AGREEMENT.MANAGE.
        { "operator-admin-role", true },
        { "operator-owner-role", true },
        // A role without the permission, on either side.
        { "manager-manager-role", false },
        { "manager-dispatcher-role", false },
        { "manager-accountant-role", false },
        { "manager-driver-role", false },
        { "manager-member-role", false },
        { "operator-dispatcher-role", false },
        { "operator-driver-role", false },
        { "operator-member-role", false },
        // Inactive party with the permission.
        { "manager-admin-suspended", false },
        { "operator-admin-suspended", false },
        { "operator-admin-closed", false },
        // The managing party takes precedence, exactly as in the terminate use case: an inactive manager grant refuses,
        // even though the same caller is an active operator admin.
        { "manager-suspended-and-operator-active", false },
        // A manager without the permission falls through to the operator grant.
        { "manager-dispatcher-and-operator-admin", true },
        { "unrelated", false },
    };

    [Theory]
    [MemberData(nameof(Parties))]
    public void Requires_AGREEMENT_MANAGE_in_an_active_applicable_party(string scenario, bool expected)
    {
        var (vehicle, agreement) = ActiveCarrierAgreement();
        var caller = scenario switch
        {
            "manager-owner-role" => Caller(Grant(Owner, OrganizationRoleCodes.Owner)),
            "manager-admin-role" => Caller(Grant(Owner, OrganizationRoleCodes.Admin)),
            "operator-admin-role" => Caller(Grant(Carrier, OrganizationRoleCodes.Admin)),
            "operator-owner-role" => Caller(Grant(Carrier, OrganizationRoleCodes.Owner)),
            "manager-manager-role" => Caller(Grant(Owner, OrganizationRoleCodes.Manager)),
            "manager-dispatcher-role" => Caller(Grant(Owner, OrganizationRoleCodes.Dispatcher)),
            "manager-accountant-role" => Caller(Grant(Owner, OrganizationRoleCodes.Accountant)),
            "manager-driver-role" => Caller(Grant(Owner, OrganizationRoleCodes.Driver)),
            "manager-member-role" => Caller(Grant(Owner, OrganizationRoleCodes.Member)),
            "operator-dispatcher-role" => Caller(Grant(Carrier, OrganizationRoleCodes.Dispatcher)),
            "operator-driver-role" => Caller(Grant(Carrier, OrganizationRoleCodes.Driver)),
            "operator-member-role" => Caller(Grant(Carrier, OrganizationRoleCodes.Member)),
            "manager-admin-suspended" => Caller(new PartyGrant(Owner, AdminRole, IsActive: false)),
            "operator-admin-suspended" or "operator-admin-closed" => Caller(new PartyGrant(Carrier, AdminRole, IsActive: false)),
            "manager-suspended-and-operator-active" => Caller(new PartyGrant(Owner, AdminRole, IsActive: false), Grant(Carrier, OrganizationRoleCodes.Admin)),
            "manager-dispatcher-and-operator-admin" => Caller(Grant(Owner, OrganizationRoleCodes.Dispatcher), Grant(Carrier, OrganizationRoleCodes.Admin)),
            "unrelated" => Caller(),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null),
        };

        Assert.Equal(expected, AgreementTermination.CanTerminate(agreement, vehicle.ManagingParty, vehicle.IsDecommissioned, caller, Today));
    }

    [Fact]
    public void Individual_parties_terminate_through_their_own_grant()
    {
        var vehicle = Owned();
        var agreement = Activate(vehicle, vehicle.CreateOperatingAgreement(PartyReference.User(Operator), AgreementType.Lease, Today, null, null, OwnerUser, Now));

        Assert.True(AgreementTermination.CanTerminate(agreement, vehicle.ManagingParty, false, Individual(OwnerUser), Today));
        Assert.True(AgreementTermination.CanTerminate(agreement, vehicle.ManagingParty, false, Individual(Operator), Today));
        Assert.False(AgreementTermination.CanTerminate(agreement, vehicle.ManagingParty, false, Individual(Guid.CreateVersion7()), Today));
    }

    [Fact]
    public void The_agreement_owner_party_can_terminate_when_it_no_longer_manages_the_vehicle()
    {
        // The vehicle is now managed by someone else (ownership transferred): the previous owner, as the agreement's owner
        // party, still terminates through its own grant; the vehicle's new manager does too.
        var (_, agreement) = ActiveCarrierAgreement();
        var newOwner = PartyReference.User(Guid.CreateVersion7());

        Assert.True(AgreementTermination.CanTerminate(agreement, newOwner, false, Caller(Grant(Owner, OrganizationRoleCodes.Admin)), Today));
        Assert.True(AgreementTermination.CanTerminate(agreement, newOwner, false, Individual(newOwner.Id), Today));
        Assert.False(AgreementTermination.CanTerminate(agreement, newOwner, false, Caller(Grant(Owner, OrganizationRoleCodes.Dispatcher)), Today));
        Assert.False(AgreementTermination.CanTerminate(agreement, newOwner, false, Caller(new PartyGrant(Owner, AdminRole, IsActive: false)), Today));
    }

    [Fact]
    public void Only_draft_pending_and_active_agreements_can_be_terminated()
    {
        var vehicle = Owned(Owner);
        var admin = Caller(Grant(Owner, OrganizationRoleCodes.Admin));
        bool Can(VehicleOperatingAgreement a, DateOnly? on = null) => AgreementTermination.CanTerminate(a, vehicle.ManagingParty, false, admin, on ?? Today);

        var draft = vehicle.CreateOperatingAgreement(Carrier, AgreementType.ServiceContract, Today, Today.AddDays(5), null, OwnerUser, Now);
        Assert.Equal(AgreementStatus.Draft, draft.StatusOn(Today));
        Assert.True(Can(draft));

        vehicle.SubmitOperatingAgreement(draft.Id, Now);
        Assert.Equal(AgreementStatus.PendingVerification, draft.StatusOn(Today));
        Assert.True(Can(draft));

        vehicle.VerifyOperatingAgreement(draft.Id, PlatformOperator, Now);
        Assert.Equal(AgreementStatus.Active, draft.StatusOn(Today));
        Assert.True(Can(draft));
        Assert.True(Can(draft, Today.AddDays(5)));

        // Past its end date the active agreement is EXPIRED (as of today), and expired agreements cannot be terminated.
        Assert.Equal(AgreementStatus.Expired, draft.StatusOn(Today.AddDays(6)));
        Assert.False(Can(draft, Today.AddDays(6)));

        vehicle.TerminateOperatingAgreement(draft.Id, OwnerUser, null, Now);
        Assert.False(Can(draft));

        var rejected = vehicle.CreateOperatingAgreement(Carrier, AgreementType.ServiceContract, Today.AddDays(10), null, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(rejected.Id, Now);
        vehicle.RejectOperatingAgreement(rejected.Id, PlatformOperator, "Missing contract.", Now);
        Assert.False(Can(rejected));
    }

    [Fact]
    public void A_decommissioned_vehicle_blocks_termination_for_every_party()
    {
        var (vehicle, agreement) = ActiveCarrierAgreement();

        Assert.False(AgreementTermination.CanTerminate(agreement, vehicle.ManagingParty, vehicleDecommissioned: true, Caller(Grant(Owner, OrganizationRoleCodes.Owner)), Today));
        Assert.False(AgreementTermination.CanTerminate(agreement, vehicle.ManagingParty, vehicleDecommissioned: true, Caller(Grant(Carrier, OrganizationRoleCodes.Admin)), Today));
    }

    [Fact]
    public void The_status_rule_is_the_one_the_domain_enforces()
    {
        var vehicle = Owned(Owner);
        var agreement = vehicle.CreateOperatingAgreement(Carrier, AgreementType.ServiceContract, Today, null, null, OwnerUser, Now);
        vehicle.TerminateOperatingAgreement(agreement.Id, OwnerUser, null, Now);

        Assert.False(agreement.IsTerminableOn(Today));
        Fails(() => vehicle.TerminateOperatingAgreement(agreement.Id, OwnerUser, null, Now), "Agreement.NotTerminable");
    }

    private static (Vehicle Vehicle, VehicleOperatingAgreement Agreement) ActiveCarrierAgreement()
    {
        var vehicle = Owned(Owner);
        var agreement = vehicle.CreateOperatingAgreement(Carrier, AgreementType.ServiceContract, Today, null, null, OwnerUser, Now);
        return (vehicle, Activate(vehicle, agreement));
    }

    private static VehicleOperatingAgreement Activate(Vehicle vehicle, VehicleOperatingAgreement agreement)
    {
        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        return vehicle.VerifyOperatingAgreement(agreement.Id, PlatformOperator, Now);
    }

    private static PartyGrant Grant(PartyReference organization, string role) => new(organization, VehicleRolePolicy.PermissionsOf([role]), IsActive: true);

    /// <summary>A caller as <c>VehicleCallerResolver</c> builds it: always themself, plus their organization grants.</summary>
    private static VehicleCaller Caller(params PartyGrant[] organizations)
    {
        var userId = Guid.CreateVersion7();
        return new VehicleCaller(userId, [new PartyGrant(PartyReference.User(userId), VehicleRolePolicy.Individual, IsActive: true), .. organizations]);
    }

    private static VehicleCaller Individual(Guid userId) =>
        new(userId, [new PartyGrant(PartyReference.User(userId), VehicleRolePolicy.Individual, IsActive: true)]);
}
