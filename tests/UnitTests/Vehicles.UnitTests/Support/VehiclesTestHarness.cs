using Identity.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using Organizations.Contracts;
using Vehicles.Application.Access;
using Vehicles.Application.Agreements;
using Vehicles.Application.Common;
using Vehicles.Application.Documents;
using Vehicles.Application.Eligibility;
using Vehicles.Application.Inspections;
using Vehicles.Application.Ownerships;
using Vehicles.Application.Verification;
using Vehicles.Application.Vehicles;
using Vehicles.Domain.Vehicles;

namespace Vehicles.UnitTests.Support;

/// <summary>Wires the real Vehicles use cases to in-memory persistence and fake Identity, Organizations, clock and current user.</summary>
internal sealed class VehiclesTestHarness
{
    public FakeClock Clock { get; } = new();

    public FakeCurrentUser CurrentUser { get; } = new();

    public FakeUserDirectory Users { get; } = new();

    public FakeOrganizationDirectory Organizations { get; } = new();

    public InMemoryVehiclesStore Store { get; } = new();

    private VehicleCallerResolver Callers => new(CurrentUser, Organizations);

    private VehicleContextLoader Loader => new(Store, Callers, Clock);

    private PartyDirectory Parties => new(Users, Organizations);

    public RegisterVehicleHandler Register() => new(Callers, Store, Store, Store, Store, Clock, NullLogger<RegisterVehicleHandler>.Instance);

    public VehicleCommandsHandler Commands() => new(Loader, Store, Store, Store, Store);

    public VehicleQueriesHandler Queries() => new(Loader, Callers, Store, Store, Clock);

    public OwnershipHandler Ownerships() => new(Loader, Store, Parties, Store, Store);

    public AgreementHandler Agreements() => new(Loader, Callers, Store, Store, Parties, Store, Store, Clock);

    public AgreementManagementAuthorization AgreementAuthorization() => new(Loader);

    public VehicleDocumentHandler Documents() => new(Loader, Store, Store, Store);

    public InspectionHandler Inspections() => new(Loader, Store, Store, Store);

    public CheckEligibilityHandler Eligibility() => new(Loader, new EligibilityEvaluator(Store));

    public VerificationHandler Verification() => new(Store, Store, Callers, Store, Store, Store, Clock, NullLogger<VerificationHandler>.Instance);

    public Guid NewUser(bool active = true)
    {
        var id = Guid.CreateVersion7();
        Users.Users[id] = new UserIdentity(id, $"user.{id:N}@example.com", false, null, false, active, "Test User");
        return id;
    }

    public Guid SignIn(Guid userId)
    {
        CurrentUser.UserId = userId;
        return userId;
    }

    public Guid SignInNewUser() => SignIn(NewUser());

    public Guid NewOrganization(string type = "TRANSPORT_COMPANY", string status = OrganizationStatusCodes.Active)
    {
        var id = Guid.CreateVersion7();
        Organizations.Organizations[id] = new OrganizationInfo(id, $"ORG-{id:N}"[..12], "Org", type, status);
        return id;
    }

    public Guid NewMember(Guid organizationId, params string[] roles)
    {
        var userId = NewUser();
        Organizations.Memberships[(organizationId, userId)] = roles;
        return userId;
    }

    public void SetOrganizationStatus(Guid organizationId, string status) =>
        Organizations.Organizations[organizationId] = Organizations.Organizations[organizationId] with { Status = status };

    public static VehicleSpecificationInput Spec(string type = "TRUCK", string? body = "BOX", decimal payload = 8_000m) =>
        new(type, body, "Hino", "500", 2022, "White", 15_000m, payload, 9.5m, 2.5m, 3.2m, 40m, false, null, null, "MANUAL", null);

    /// <summary>Registers a vehicle as the current user, for themself or for <paramref name="organizationId"/>.</summary>
    public async Task<Vehicle> RegisterAsync(Guid? organizationId = null, string plate = "51C-123.45")
    {
        var result = await Register().HandleAsync(
            new RegisterVehicleCommand(plate, Spec(), organizationId is null ? "USER" : "ORGANIZATION", organizationId, VehicleBuilder.Today.AddYears(-1)),
            CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        return Store.Vehicles.Single(v => v.Id == result.Value.Id);
    }

    /// <summary>Verifies the vehicle's pending ownership claim as a new platform operator, then signs the previous user back in.</summary>
    public async Task VerifyPendingOwnershipAsync(Vehicle vehicle)
    {
        var previous = CurrentUser.UserId;
        SignInNewUser();
        var result = await Verification().VerifyOwnershipAsync(vehicle.Id, vehicle.PendingOwnershipClaim!.Id, CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        CurrentUser.UserId = previous;
    }

    public async Task<T> AsPlatformOperatorAsync<T>(Func<Task<T>> action)
    {
        var previous = CurrentUser.UserId;
        SignInNewUser();
        try
        {
            return await action();
        }
        finally
        {
            CurrentUser.UserId = previous;
        }
    }
}
