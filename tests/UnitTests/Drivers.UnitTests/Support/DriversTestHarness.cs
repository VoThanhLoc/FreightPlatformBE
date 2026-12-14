using Drivers.Application.Access;
using Drivers.Application.Affiliations;
using Drivers.Application.Assignments;
using Drivers.Application.Common;
using Drivers.Application.Documents;
using Drivers.Application.Eligibility;
using Drivers.Application.Licenses;
using Drivers.Application.Profiles;
using Drivers.Application.Verification;
using Drivers.Domain.Drivers;
using Identity.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using Organizations.Contracts;
using Vehicles.Contracts;

namespace Drivers.UnitTests.Support;

/// <summary>Wires the real Drivers use cases to in-memory persistence and fake Identity, Organizations, Vehicles, clock and current user.</summary>
internal sealed class DriversTestHarness
{
    public FakeClock Clock { get; } = new();

    public FakeCurrentUser CurrentUser { get; } = new();

    public FakeUserDirectory Users { get; } = new();

    public FakeOrganizationDirectory Organizations { get; } = new();

    public FakeVehicleDirectory Vehicles { get; } = new();

    public InMemoryDriversStore Store { get; } = new();

    private DriverCallerResolver Callers => new(CurrentUser, Organizations);

    private DriverContextLoader Loader => new(Store, Callers, Clock);

    private DriverEligibilityEvaluator Evaluator => new(Users, Organizations, Store);

    public DriverProfileHandler Profiles() => new(Loader, Callers, Store, Store, Store, Store, Users, Store, Store, Clock, NullLogger<DriverProfileHandler>.Instance);

    public LicenseHandler Licenses() => new(Loader, Store, Store, Store, Store, Store, Store);

    public DriverDocumentHandler Documents() => new(Loader, Store, Store, Store);

    public AffiliationHandler Affiliations() => new(Callers, Loader, Store, Store, Store, Store, Organizations, Users, Store, Store, Clock);

    public AffiliationManagementAuthorization AffiliationAuthorization() => new(Callers);

    public AssignmentHandler Assignments() => new(Callers, Store, Store, Store, Store, Vehicles, Evaluator, Store, Store, Clock);

    public CheckDriverEligibilityHandler Eligibility() => new(Loader, Vehicles, Evaluator);

    public DriverVerificationHandler Verification() =>
        new(Callers, Store, Store, Store, Store, Store, Store, Users, Store, Store, Clock, NullLogger<DriverVerificationHandler>.Instance);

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

    public Guid NewOrganization(string status = OrganizationStatusCodes.Active)
    {
        var id = Guid.CreateVersion7();
        Organizations.Organizations[id] = new OrganizationInfo(id, $"ORG-{id:N}"[..12], "Org", "TRANSPORT_COMPANY", status);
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

    /// <summary>A new user who registers a driver profile; the previous user is signed back in.</summary>
    public async Task<Driver> NewDriverAsync(Guid? userId = null)
    {
        var previous = CurrentUser.UserId;
        SignIn(userId ?? NewUser());
        var result = await Profiles().RegisterMeAsync(new DriverProfileCommand(2015, "Da Nang"), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        CurrentUser.UserId = previous;
        return Store.Drivers.Single(d => d.Id == result.Value.Id);
    }

    /// <summary>A driver with a verified licence of <paramref name="classCode"/> (recorded by the driver, verified by a platform operator).</summary>
    public async Task<Driver> NewVerifiedDriverAsync(string classCode = "C", Guid? userId = null)
    {
        var driver = await NewDriverAsync(userId);
        var previous = CurrentUser.UserId;
        SignIn(driver.UserId);
        var number = $"79{Random.Shared.NextInt64(1_000_000_000, 9_999_999_999)}";
        var added = await Licenses().AddAsync(
            new AddLicenseCommand(driver.Id, classCode, number, DriverBuilder.Today.AddYears(-2), DriverBuilder.Today.AddYears(3), "Department of Transport", null), CancellationToken.None);
        Assert.True(added.IsSuccess, added.Error?.Code);
        Assert.True((await Licenses().SubmitAsync(driver.Id, added.Value.Id, CancellationToken.None)).IsSuccess);
        SignInNewUser();
        var verified = await Verification().VerifyLicenseAsync(driver.Id, added.Value.Id, CancellationToken.None);
        Assert.True(verified.IsSuccess, verified.Error?.Code);
        CurrentUser.UserId = previous;
        return driver;
    }

    /// <summary>Makes the driver's user a DRIVER member of the organization and affiliates them as an OWNER of it.</summary>
    public async Task<Guid> AffiliateAsync(Driver driver, Guid organizationId)
    {
        Organizations.Memberships[(organizationId, driver.UserId)] = [OrganizationRoleCodes.Driver];
        var previous = CurrentUser.UserId;
        SignIn(NewMember(organizationId, OrganizationRoleCodes.Owner));
        var result = await Affiliations().CreateAsync(new CreateAffiliationCommand(organizationId, driver.UserId, "EMPLOYEE", null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        CurrentUser.UserId = previous;
        return result.Value.Id;
    }

    /// <summary>An active vehicle owned (verified) by <paramref name="owner"/>.</summary>
    public Guid NewVehicle(VehicleParty owner, decimal grossWeight = 15_000m, string type = "TRUCK", IReadOnlyList<VehicleParty>? operators = null, string status = "ACTIVE")
    {
        var id = Guid.CreateVersion7();
        Vehicles.Vehicles[id] = new VehicleFacts(id, type, status, grossWeight, false, null, null, null, owner, operators ?? []);
        return id;
    }

    public static VehicleParty OrganizationParty(Guid organizationId) => new("ORGANIZATION", organizationId);

    public static VehicleParty UserParty(Guid userId) => new("USER", userId);
}
