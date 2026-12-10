using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Freight.Api.IntegrationTests.Identity;
using Freight.Api.IntegrationTests.SqlServer;
using Freight.Api.IntegrationTests.Support;
using Identity.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Organizations.Infrastructure.Persistence;

namespace Freight.Api.IntegrationTests.Organizations;

/// <summary>
/// One temporary database per test class, migrated with the Identity and the Organizations migrations, each through its
/// own context (as a deployment would apply them; never at application startup). Does nothing when the opt-in SQL Server
/// variable is not set.
/// </summary>
public sealed class OrganizationsDatabaseFixture : IAsyncLifetime
{
    private TemporaryDatabase? _database;

    public FreightApiFactory Factory { get; private set; } = null!;

    internal string ConnectionString => _database!.ConnectionString;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SqlServerFactAttribute.EnvironmentVariable)))
        {
            return;
        }

        _database = await TemporaryDatabase.CreateAsync();
        Factory = new FreightApiFactory("Production", _database.ConnectionString);
        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<OrganizationsDbContext>().Database.MigrateAsync();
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

    /// <summary>Runs <paramref name="action"/> with services from a fresh request scope (its own DbContext).</summary>
    public async Task WithScopeAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    public async Task<List<string>> QueryAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return rows;
    }

    public async Task<int> ExecuteSqlAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteNonQueryAsync();
    }

    /// <summary>Registers and signs in a new account; returns its access token and user id.</summary>
    public async Task<TestUser> SignUpAsync(string? email = null)
    {
        email ??= IdentityDatabaseFixture.NewEmail();
        var client = Factory.CreateClient();
        var register = await client.PostAsJsonAsync("/api/auth/register", new { email, password = AuthFlowTests.Password, confirmPassword = AuthFlowTests.Password, fullName = "Org Test User" });
        Assert.Equal(201, (int)register.StatusCode);
        var login = await client.PostAsJsonAsync("/api/auth/login", new { identifier = email, password = AuthFlowTests.Password, deviceName = "Integration test" });
        Assert.Equal(200, (int)login.StatusCode);
        var json = await login.Content.ReadFromJsonAsync<JsonElement>();
        return new TestUser(json.GetProperty("user").GetProperty("id").GetGuid(), email.ToLowerInvariant(), json.GetProperty("accessToken").GetString()!);
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, TestUser? user, object? body = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        if (user is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        }

        return await Factory.CreateClient().SendAsync(request);
    }

    public async Task<JsonElement> SendOkAsync(HttpMethod method, string path, TestUser user, object? body = null, int expectedStatus = 200)
    {
        var response = await SendAsync(method, path, user, body);
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(expectedStatus == (int)response.StatusCode, $"{method} {path}: expected {expectedStatus}, got {(int)response.StatusCode}: {content}");
        return string.IsNullOrEmpty(content) ? default : JsonDocument.Parse(content).RootElement.Clone();
    }

    /// <summary>Creates an organization owned by <paramref name="owner"/>; returns its id.</summary>
    public async Task<Guid> CreateOrganizationAsync(TestUser owner, string? code = null)
    {
        code ??= $"ORG-{Guid.NewGuid():N}"[..20];
        var json = await SendOkAsync(HttpMethod.Post, "/api/organizations", owner, new { organizationCode = code, organizationName = "Integration Org", organizationType = "TRANSPORT_COMPANY" }, 201);
        return json.GetProperty("id").GetGuid();
    }

    /// <summary>Invites a new account with <paramref name="roles"/> and accepts as that account; returns it with its member id.</summary>
    public async Task<(TestUser User, Guid MemberId)> AddMemberAsync(Guid organizationId, TestUser inviter, params string[] roles)
    {
        var user = await SignUpAsync();
        var invitation = await SendOkAsync(HttpMethod.Post, $"/api/organizations/{organizationId}/invitations", inviter, new { email = user.Email, roles }, 201);
        var accepted = await SendOkAsync(HttpMethod.Post, "/api/organization-invitations/accept", user, new { token = invitation.GetProperty("token").GetString() });
        return (user, accepted.GetProperty("memberId").GetGuid());
    }
}

public sealed record TestUser(Guid Id, string Email, string AccessToken);
