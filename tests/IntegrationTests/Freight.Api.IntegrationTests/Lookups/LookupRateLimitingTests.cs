using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Freight.Api.IntegrationTests.Identity;
using Freight.Api.IntegrationTests.SqlServer;
using Freight.Api.IntegrationTests.Support;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Organizations.Infrastructure.Persistence;
using Vehicles.Infrastructure.Persistence;

namespace Freight.Api.IntegrationTests.Lookups;

/// <summary>The production lookup limit: 30 requests per minute (one fixed window).</summary>
public sealed class LookupRateLimitedApiFactory(string connectionString) : FreightApiFactory("Production", connectionString)
{
    public const int Limit = 30;

    protected override int LookupRateLimitPermits => Limit;
}

/// <summary>Its own temporary database and application, so no other test consumes the lookup budget.</summary>
public sealed class LookupRateLimitFixture : IAsyncLifetime
{
    private TemporaryDatabase? _database;

    public LookupRateLimitedApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SqlServerFactAttribute.EnvironmentVariable)))
        {
            return;
        }

        _database = await TemporaryDatabase.CreateAsync();
        Factory = new LookupRateLimitedApiFactory(_database.ConnectionString);
        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<OrganizationsDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<VehiclesDbContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_database is null)
        {
            return;
        }

        await Factory.DisposeAsync();
        await _database.DisposeAsync();
    }
}

/// <summary>
/// The <c>lookup</c> rate-limit policy over HTTP: one budget per authenticated user shared by both lookup endpoints,
/// separate partitions per user, and anonymous callers limited in their own (per-IP) partition.
/// </summary>
public sealed class LookupRateLimitingTests(LookupRateLimitFixture fixture) : IClassFixture<LookupRateLimitFixture>
{
    [SqlServerFact]
    public async Task Each_user_has_thirty_lookups_per_minute_across_both_endpoints()
    {
        var (first, firstVehicle) = await UserWithVehicleAsync();
        var (second, secondVehicle) = await UserWithVehicleAsync();

        // Mixed endpoints draw on the same per-user budget; 200 and 404 both count.
        for (var i = 0; i < LookupRateLimitedApiFactory.Limit; i++)
        {
            var url = i % 2 == 0
                ? $"/api/identity/user-lookup?vehicleId={firstVehicle}&email={Uri.EscapeDataString($"n{i}@example.com")}"
                : $"/api/organization-directory?vehicleId={firstVehicle}&search=abc";
            var allowed = await SendAsync(url, first);
            Assert.True((int)allowed.StatusCode is 200 or 404, $"request {i + 1}: {(int)allowed.StatusCode}");
        }

        foreach (var url in new[] { $"/api/identity/user-lookup?vehicleId={firstVehicle}&email=x%40example.com", $"/api/organization-directory?vehicleId={firstVehicle}&search=abc" })
        {
            var limited = await ProblemResponse.ReadAsync(await SendAsync(url, first));
            Assert.Equal(429, (int)limited.Response.StatusCode);
            Assert.Equal("application/problem+json", limited.Response.Content.Headers.ContentType?.MediaType);
            Assert.True(limited.Response.Headers.Contains("Retry-After"));
        }

        // Another user has an untouched budget.
        Assert.Equal(200, (int)(await SendAsync($"/api/organization-directory?vehicleId={secondVehicle}&search=abc", second)).StatusCode);
    }

    [SqlServerFact]
    public async Task Anonymous_callers_are_limited_too_and_never_use_a_users_budget()
    {
        var (user, vehicleId) = await UserWithVehicleAsync();
        var url = $"/api/organization-directory?vehicleId={vehicleId}&search=abc";

        for (var i = 0; i < LookupRateLimitedApiFactory.Limit; i++)
        {
            Assert.Equal(401, (int)(await SendAsync(url, null)).StatusCode);
        }

        Assert.Equal(429, (int)(await SendAsync(url, null)).StatusCode);

        // An invalid token is anonymous as well: it cannot borrow a user's partition.
        Assert.Equal(429, (int)(await SendAsync(url, "not-a-valid-token")).StatusCode);

        // The authenticated user behind the same address is unaffected.
        Assert.Equal(200, (int)(await SendAsync(url, user)).StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(string url, string? accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await fixture.Factory.CreateClient().SendAsync(request);
    }

    /// <summary>Registers, signs in and registers a personal vehicle (no verification needed to manage its agreements).</summary>
    private async Task<(string AccessToken, Guid VehicleId)> UserWithVehicleAsync()
    {
        var client = fixture.Factory.CreateClient();
        var email = IdentityDatabaseFixture.NewEmail();
        Assert.Equal(201, (int)(await client.PostAsJsonAsync("/api/auth/register", new { email, password = AuthFlowTests.Password, confirmPassword = AuthFlowTests.Password, fullName = "Rate Limit User" })).StatusCode);
        var login = await (await client.PostAsJsonAsync("/api/auth/login", new { identifier = email, password = AuthFlowTests.Password, deviceName = "Integration test" })).Content.ReadFromJsonAsync<JsonElement>();
        var token = login.GetProperty("accessToken").GetString() ?? throw new InvalidOperationException("No access token.");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/vehicles")
        {
            Content = JsonContent.Create(new
            {
                licensePlate = Vehicles.VehiclesDatabaseFixture.NewPlate(),
                specification = Vehicles.VehiclesDatabaseFixture.Specification(),
                ownerType = "USER",
                ownershipStartDate = "2025-06-01",
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var vehicle = await client.SendAsync(request);
        Assert.Equal(201, (int)vehicle.StatusCode);
        return (token, (await vehicle.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
    }
}
