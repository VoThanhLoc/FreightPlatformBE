using System.Net.Http.Json;
using System.Text.Json;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Vehicles.Infrastructure.Persistence;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// A temporary database migrated with the Identity, Organizations and Vehicles migrations (each through its own context,
/// as a deployment would), reusing the Organizations fixture's helpers. Does nothing unless the opt-in SQL Server variable is set.
/// </summary>
public sealed class VehiclesDatabaseFixture : IAsyncLifetime
{
    public const string Today = "2026-01-01";

    public OrganizationsDatabaseFixture Inner { get; } = new();

    public FreightApiFactory Factory => Inner.Factory;

    public async Task InitializeAsync()
    {
        await Inner.InitializeAsync();
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SqlServer.SqlServerFactAttribute.EnvironmentVariable)))
        {
            return;
        }

        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<VehiclesDbContext>().Database.MigrateAsync();
    }

    public Task DisposeAsync() => Inner.DisposeAsync();

    public Task<TestUser> SignUpAsync() => Inner.SignUpAsync();

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, TestUser? user, object? body = null) => Inner.SendAsync(method, path, user, body);

    public Task<JsonElement> SendOkAsync(HttpMethod method, string path, TestUser user, object? body = null, int expectedStatus = 200) =>
        Inner.SendOkAsync(method, path, user, body, expectedStatus);

    public Task<List<string>> QueryAsync(string sql, params (string Name, object Value)[] parameters) => Inner.QueryAsync(sql, parameters);

    public Task<int> ExecuteSqlAsync(string sql, params (string Name, object Value)[] parameters) => Inner.ExecuteSqlAsync(sql, parameters);

    public Task WithScopeAsync(Func<IServiceProvider, Task> action) => Inner.WithScopeAsync(action);

    /// <summary>A new account granted the global PLATFORM_ADMIN role (the documented first-admin SQL; no API grants it).</summary>
    public async Task<TestUser> SignUpPlatformAdminAsync()
    {
        var admin = await SignUpAsync();
        await ExecuteSqlAsync("""
            INSERT INTO [identity].[UserRoles] (UserId, RoleId, AssignedAt, AssignedByUserId)
            SELECT @user, r.Id, SYSDATETIMEOFFSET(), NULL FROM [identity].[Roles] r WHERE r.Code = 'PLATFORM_ADMIN'
            """, ("@user", admin.Id));
        return admin;
    }

    public static string NewPlate() => $"51C{Random.Shared.Next(10_000_000, 99_999_999)}";

    public static object Specification(decimal payload = 8000m) => new
    {
        vehicleType = "TRUCK",
        bodyType = "BOX",
        manufacturer = "Hino",
        model = "500",
        manufactureYear = 2022,
        designGrossWeight = 15000.50m,
        payloadCapacity = payload,
        length = 9.5m,
        width = 2.45m,
        height = 3.2m,
        volume = 40.25m,
        hasTrailer = false,
        transmissionType = "MANUAL",
    };

    /// <summary>Registers a vehicle for <paramref name="owner"/> (or their organization); returns its id.</summary>
    public async Task<Guid> RegisterVehicleAsync(TestUser owner, Guid? organizationId = null, string? plate = null)
    {
        var json = await SendOkAsync(HttpMethod.Post, "/api/vehicles", owner, new
        {
            licensePlate = plate ?? NewPlate(),
            specification = Specification(),
            ownerType = organizationId is null ? "USER" : "ORGANIZATION",
            ownerOrganizationId = organizationId,
            ownershipStartDate = "2025-06-01",
        }, 201);
        return json.GetProperty("id").GetGuid();
    }

    /// <summary>Registers a vehicle and has <paramref name="admin"/> verify its ownership claim.</summary>
    public async Task<Guid> RegisterVerifiedVehicleAsync(TestUser owner, TestUser admin, Guid? organizationId = null)
    {
        var vehicleId = await RegisterVehicleAsync(owner, organizationId);
        var current = await SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}/ownerships", owner);
        var claimId = current.GetProperty("items")[0].GetProperty("id").GetGuid();
        await SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/ownerships/{claimId}/verify", admin);
        return vehicleId;
    }

    public static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return string.IsNullOrEmpty(body) ? null : JsonDocument.Parse(body).RootElement.TryGetProperty("errorCode", out var code) ? code.GetString() : null;
    }

    public static Task<JsonElement> ReadAsync(HttpResponseMessage response) => response.Content.ReadFromJsonAsync<JsonElement>();
}
