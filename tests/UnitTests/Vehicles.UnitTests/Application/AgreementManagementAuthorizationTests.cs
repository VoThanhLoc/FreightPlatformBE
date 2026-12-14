using BuildingBlocks.Contracts;
using Organizations.Contracts;
using Vehicles.Application.Agreements;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// <c>IVehicleAgreementAuthorization</c>, which scopes the party lookups: it must answer exactly as creating an agreement
/// authorizes (same allowed callers, same 404 / 403 / 422 denials).
/// </summary>
public sealed class AgreementManagementAuthorizationTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    public static TheoryData<string, ResourceAccessOutcome, string?> Scenarios() => new()
    {
        { "personal-owner", ResourceAccessOutcome.Allowed, null },
        { "personal-owner-unverified", ResourceAccessOutcome.Allowed, null },
        { "org-owner", ResourceAccessOutcome.Allowed, null },
        { "org-admin", ResourceAccessOutcome.Allowed, null },
        { "org-manager", ResourceAccessOutcome.Forbidden, "Vehicle.Forbidden" },
        { "org-dispatcher", ResourceAccessOutcome.Forbidden, "Vehicle.Forbidden" },
        { "org-accountant", ResourceAccessOutcome.Forbidden, "Vehicle.Forbidden" },
        { "org-driver", ResourceAccessOutcome.Forbidden, "Vehicle.Forbidden" },
        { "org-owner-suspended", ResourceAccessOutcome.Rejected, "Vehicle.PartyNotActive" },
        { "org-admin-closed", ResourceAccessOutcome.Rejected, "Vehicle.PartyNotActive" },
        { "operator-admin", ResourceAccessOutcome.Forbidden, "Vehicle.Forbidden" },
        { "unrelated", ResourceAccessOutcome.NotFound, "Vehicle.NotFound" },
        { "unknown-vehicle", ResourceAccessOutcome.NotFound, "Vehicle.NotFound" },
    };

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task Answers_like_agreement_creation(string scenario, ResourceAccessOutcome expected, string? expectedCode)
    {
        var (harness, vehicleId) = await ScenarioAsync(scenario);

        var access = await harness.AgreementAuthorization().AuthorizeAgreementManagementAsync(vehicleId, None);

        Assert.Equal(expected, access.Outcome);
        Assert.Equal(expectedCode, access.ErrorCode);
        Assert.Equal(expectedCode is null, access.ErrorMessage is null);

        // Parity: the create use case reaches its authorization verdict the same way. Only verified vehicles can carry
        // agreements, so an unverified owner passes authorization and then meets the ownership rule instead.
        if (scenario is not ("unknown-vehicle" or "personal-owner-unverified"))
        {
            var created = await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicleId, "SERVICE_CONTRACT", "USER", harness.NewUser(), null, Today, null, null), None);
            Assert.Equal(expectedCode, created.Error?.Code);
        }
    }

    private static async Task<(VehiclesTestHarness Harness, Guid VehicleId)> ScenarioAsync(string scenario)
    {
        var harness = new VehiclesTestHarness();
        if (scenario.StartsWith("personal", StringComparison.Ordinal))
        {
            harness.SignInNewUser();
            var personal = await harness.RegisterAsync();
            if (scenario == "personal-owner")
            {
                await harness.VerifyPendingOwnershipAsync(personal);
            }

            return (harness, personal.Id);
        }

        var organization = harness.NewOrganization();
        harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(organization);
        await harness.VerifyPendingOwnershipAsync(vehicle);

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
            case "org-owner-suspended":
                harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Suspended);
                break;
            case "org-admin-closed":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Admin));
                harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Closed);
                break;
            case "operator-admin":
                var carrier = harness.NewOrganization();
                var carrierAdmin = harness.NewMember(carrier, OrganizationRoleCodes.Admin);
                var agreement = await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "ORGANIZATION", null, carrier, Today, null, null), None);
                await harness.Agreements().SubmitAsync(vehicle.Id, agreement.Value.Id, None);
                var verified = await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicle.Id, agreement.Value.Id, None));
                Assert.True(verified.IsSuccess, verified.Error?.Code);
                harness.SignIn(carrierAdmin);
                break;
            case "unrelated":
                harness.SignInNewUser();
                break;
            case "unknown-vehicle":
                return (harness, Guid.CreateVersion7());
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
        }

        return (harness, vehicle.Id);
    }
}
