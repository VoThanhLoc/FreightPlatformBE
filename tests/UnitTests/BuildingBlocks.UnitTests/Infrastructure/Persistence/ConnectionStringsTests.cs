using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;

namespace BuildingBlocks.UnitTests.Infrastructure.Persistence;

public sealed class ConnectionStringsTests
{
    private static IConfiguration Configuration(string? value) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:FreightPlatformDb"] = value })
            .Build();

    [Fact]
    public void Returns_the_configured_connection_string()
    {
        var configuration = Configuration("Server=x;Database=y;Trusted_Connection=True");

        Assert.Equal("Server=x;Database=y;Trusted_Connection=True", configuration.GetRequiredConnectionString(ConnectionStrings.FreightPlatformDb));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Fails_fast_with_guidance_when_missing(string? value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            Configuration(value).GetRequiredConnectionString(ConnectionStrings.FreightPlatformDb));

        Assert.Contains("FreightPlatformDb", exception.Message, StringComparison.Ordinal);
        Assert.Contains("ConnectionStrings__FreightPlatformDb", exception.Message, StringComparison.Ordinal);
    }
}
