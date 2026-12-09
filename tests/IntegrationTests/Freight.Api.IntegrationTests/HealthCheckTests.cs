using Freight.Api.IntegrationTests.Support;

namespace Freight.Api.IntegrationTests;

/// <summary>Liveness vs readiness while the database is unreachable (deterministic; no SQL Server required).</summary>
public sealed class HealthCheckTests(ProductionApiFactory factory) : IClassFixture<ProductionApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Liveness_is_healthy_even_when_the_database_is_unreachable()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Readiness_is_unhealthy_when_the_database_is_unreachable()
    {
        var response = await _client.GetAsync("/health/ready");

        Assert.Equal(503, (int)response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Readiness_response_does_not_expose_connection_details()
    {
        var body = await (await _client.GetAsync("/health/ready")).Content.ReadAsStringAsync();

        Assert.DoesNotContain("127.0.0.1", body, StringComparison.Ordinal);
        Assert.DoesNotContain("FreightPlatformDb", body, StringComparison.Ordinal);
        Assert.DoesNotContain("SqlException", body, StringComparison.Ordinal);
    }
}

public sealed class StartupConfigurationTests
{
    [Fact]
    public void Startup_fails_fast_when_the_database_connection_string_is_missing()
    {
        using var factory = new FreightApiFactory("Production", databaseConnectionString: string.Empty);

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("Connection string 'FreightPlatformDb' is not configured", exception.ToString(), StringComparison.Ordinal);
    }
}
