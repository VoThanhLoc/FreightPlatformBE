using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Freight.Api.IntegrationTests.SqlServer;
using Freight.Api.IntegrationTests.Support;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Freight.Api.IntegrationTests.Identity;

/// <summary>
/// One temporary database per test class, migrated with the Identity migrations (exactly as a deployment would apply
/// them; never at application startup). Does nothing when the opt-in SQL Server variable is not set.
/// </summary>
public sealed class IdentityDatabaseFixture : IAsyncLifetime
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

    public async Task WithContextAsync(Func<IdentityDbContext, Task> action)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<IdentityDbContext>());
    }

    /// <summary>Runs SQL against the test database (used to simulate the passage of time or administrative changes).</summary>
    public async Task ExecuteSqlAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new Microsoft.Data.SqlClient.SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new Microsoft.Data.SqlClient.SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    public static string NewEmail() => $"user.{Guid.NewGuid():N}@example.com";

    public async Task<HttpResponseMessage> RegisterAsync(string email, string password = AuthFlowTests.Password) =>
        await Factory.CreateClient().PostAsJsonAsync("/api/auth/register", new { email, password, confirmPassword = password, fullName = "Integration User" });

    public async Task<HttpResponseMessage> LoginAsync(string identifier, string password = AuthFlowTests.Password) =>
        await Factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { identifier, password, deviceName = "Integration test" });

    public async Task<JsonElement> RegisterAndLoginAsync(string email)
    {
        Assert.Equal(201, (int)(await RegisterAsync(email)).StatusCode);
        var login = await LoginAsync(email);
        Assert.Equal(200, (int)login.StatusCode);
        return await login.Content.ReadFromJsonAsync<JsonElement>();
    }

    public async Task<HttpResponseMessage> RefreshAsync(string refreshToken) =>
        await Factory.CreateClient().PostAsJsonAsync("/api/auth/refresh-token", new { refreshToken });

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string accessToken, object? body = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await Factory.CreateClient().SendAsync(request);
    }
}
