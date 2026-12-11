using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Drivers.Infrastructure.Persistence;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.Support;
using Freight.Api.IntegrationTests.Vehicles;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Freight.Api.IntegrationTests.Drivers;

/// <summary>
/// A temporary database migrated with the Identity, Organizations, Vehicles and Drivers migrations (each through its own
/// context, as a deployment would), reusing the Vehicles fixture's helpers. Does nothing unless the opt-in SQL Server
/// variable is set.
/// </summary>
public sealed class DriversDatabaseFixture : IAsyncLifetime
{
    public VehiclesDatabaseFixture Vehicles { get; } = new();

    public FreightApiFactory Factory => Vehicles.Factory;

    private WebApplicationFactory<Program>? _gated;

    private OrganizationsDatabaseFixture Organizations => Vehicles.Inner;

    /// <summary>Holds a chosen commit of a request sent with <see cref="SendGatedAsync"/> (deterministic race tests).</summary>
    public SaveGate Gate { get; } = new();

    /// <summary>The same application and database with <see cref="Gate"/> attached to <c>DriversDbContext</c>.</summary>
    private WebApplicationFactory<Program> Gated => _gated ??= Factory.WithWebHostBuilder(builder =>
        builder.ConfigureTestServices(services => services.ConfigureDbContext<DriversDbContext>(options => options.AddInterceptors(Gate))));

    public async Task InitializeAsync()
    {
        await Vehicles.InitializeAsync();
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SqlServer.SqlServerFactAttribute.EnvironmentVariable)))
        {
            return;
        }

        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DriversDbContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_gated is not null)
        {
            await _gated.DisposeAsync();
        }

        await Vehicles.DisposeAsync();
    }

    /// <summary>Like <see cref="SendAsync"/>, through the application instance with <see cref="Gate"/>.</summary>
    public async Task<HttpResponseMessage> SendGatedAsync(HttpMethod method, string path, TestUser user, object? body = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        return await Gated.CreateClient().SendAsync(request);
    }

    public Task<TestUser> SignUpAsync() => Organizations.SignUpAsync();

    public Task<TestUser> SignUpPlatformAdminAsync() => Vehicles.SignUpPlatformAdminAsync();

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, TestUser? user, object? body = null) => Organizations.SendAsync(method, path, user, body);

    public Task<JsonElement> SendOkAsync(HttpMethod method, string path, TestUser user, object? body = null, int expectedStatus = 200) =>
        Organizations.SendOkAsync(method, path, user, body, expectedStatus);

    public Task<List<string>> QueryAsync(string sql, params (string Name, object Value)[] parameters) => Organizations.QueryAsync(sql, parameters);

    public Task<int> ExecuteSqlAsync(string sql, params (string Name, object Value)[] parameters) => Organizations.ExecuteSqlAsync(sql, parameters);

    public Task<Guid> CreateOrganizationAsync(TestUser owner) => Organizations.CreateOrganizationAsync(owner);

    public Task<(TestUser User, Guid MemberId)> AddMemberAsync(Guid organizationId, TestUser inviter, params string[] roles) => Organizations.AddMemberAsync(organizationId, inviter, roles);

    public Task<Guid> RegisterVerifiedVehicleAsync(TestUser owner, TestUser admin, Guid? organizationId = null) => Vehicles.RegisterVerifiedVehicleAsync(owner, admin, organizationId);

    public static string NewLicenseNumber() => $"79{Random.Shared.NextInt64(1_000_000_000, 9_999_999_999)}";

    /// <summary>Creates the user's driver profile; returns the driver id.</summary>
    public async Task<Guid> CreateDriverAsync(TestUser user) =>
        (await SendOkAsync(HttpMethod.Post, "/api/drivers/me", user, new { professionalSinceYear = 2015, homeBase = "Da Nang" }, 201)).GetProperty("id").GetGuid();

    /// <summary>Records a draft licence; returns its id.</summary>
    public async Task<Guid> AddDraftLicenseAsync(TestUser driverUser, Guid driverId, string number, string licenseClass = "C", DateOnly? issuedOn = null)
    {
        var license = await SendOkAsync(HttpMethod.Post, $"/api/drivers/{driverId}/licenses", driverUser, new
        {
            licenseClass,
            licenseNumber = number,
            issuedOn = issuedOn ?? DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-2),
            expiresOn = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(3),
        }, 201);
        return license.GetProperty("id").GetGuid();
    }

    /// <summary>
    /// Puts a draft into PENDING_VERIFICATION directly in the database, bypassing the submission check: two drivers pending
    /// with one number (data from before the rule, or a manual correction) is what the verification re-check must handle.
    /// </summary>
    public Task<int> ForcePendingAsync(Guid licenseId) => ExecuteSqlAsync(
        "UPDATE [drivers].[DriverLicenses] SET Status = 'PENDING_VERIFICATION', SubmittedAt = SYSDATETIMEOFFSET() WHERE Id = @id AND Status = 'DRAFT'", ("@id", licenseId));

    /// <summary>Records, submits and has <paramref name="admin"/> verify a licence of <paramref name="licenseClass"/>; returns its id.</summary>
    public async Task<Guid> AddVerifiedLicenseAsync(TestUser driverUser, Guid driverId, TestUser admin, string licenseClass = "C", string? number = null)
    {
        var license = await SendOkAsync(HttpMethod.Post, $"/api/drivers/{driverId}/licenses", driverUser, new
        {
            licenseClass,
            licenseNumber = number ?? NewLicenseNumber(),
            issuedOn = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-2),
            expiresOn = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(3),
            issuingAuthority = "Department of Transport",
        }, 201);
        var licenseId = license.GetProperty("id").GetGuid();
        await SendOkAsync(HttpMethod.Post, $"/api/drivers/{driverId}/licenses/{licenseId}/submit", driverUser);
        await SendOkAsync(HttpMethod.Post, $"/api/platform/driver-verifications/drivers/{driverId}/licenses/{licenseId}/verify", admin);
        return licenseId;
    }

    /// <summary>
    /// A new account that joins <paramref name="organizationId"/> with the DRIVER role (invitation accepted), creates its driver
    /// profile with a verified licence, and is affiliated by <paramref name="owner"/>.
    /// </summary>
    public async Task<(TestUser User, Guid DriverId, Guid AffiliationId)> AddAffiliatedDriverAsync(Guid organizationId, TestUser owner, TestUser admin, string licenseClass = "C")
    {
        var (user, _) = await AddMemberAsync(organizationId, owner, "DRIVER");
        var driverId = await CreateDriverAsync(user);
        await AddVerifiedLicenseAsync(user, driverId, admin, licenseClass);
        var affiliation = await SendOkAsync(HttpMethod.Post, $"/api/organizations/{organizationId}/driver-affiliations", owner, new { driverUserId = user.Id, affiliationType = "EMPLOYEE" }, 201);
        return (user, driverId, affiliation.GetProperty("id").GetGuid());
    }

    public static object Assignment(Guid driverId, Guid vehicleId, Guid organizationId, string type = "PRIMARY") =>
        new { driverId, vehicleId, assignAs = "ORGANIZATION", organizationId, assignmentType = type };
}
