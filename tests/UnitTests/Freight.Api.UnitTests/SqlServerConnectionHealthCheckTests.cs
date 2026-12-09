using Freight.Api.HealthChecks;
using Microsoft.Data.SqlClient;

namespace Freight.Api.UnitTests;

public sealed class SqlServerConnectionHealthCheckTests
{
    private const string AppConnectionString = "Server=.\\SQLEXPRESS;Database=FreightPlatformDb;Trusted_Connection=True;TrustServerCertificate=True";

    [Fact]
    public void Probe_disables_login_retries_and_pool_blocking()
    {
        var probe = new SqlConnectionStringBuilder(
            SqlServerConnectionHealthCheck.CreateProbeConnectionString(AppConnectionString, TimeSpan.FromSeconds(5)));

        Assert.Equal(0, probe.ConnectRetryCount);
        Assert.Equal(PoolBlockingPeriod.NeverBlock, probe.PoolBlockingPeriod);
    }

    [Fact]
    public void Probe_connect_timeout_is_shorter_than_the_check_timeout()
    {
        var probe = new SqlConnectionStringBuilder(
            SqlServerConnectionHealthCheck.CreateProbeConnectionString(AppConnectionString, TimeSpan.FromSeconds(5)));

        Assert.Equal(4, probe.ConnectTimeout);
    }

    [Fact]
    public void Probe_keeps_a_shorter_configured_connect_timeout()
    {
        var probe = new SqlConnectionStringBuilder(
            SqlServerConnectionHealthCheck.CreateProbeConnectionString(AppConnectionString + ";Connect Timeout=2", TimeSpan.FromSeconds(5)));

        Assert.Equal(2, probe.ConnectTimeout);
    }

    [Fact]
    public void Probe_targets_the_same_server_database_and_authentication()
    {
        var probe = new SqlConnectionStringBuilder(
            SqlServerConnectionHealthCheck.CreateProbeConnectionString(AppConnectionString, TimeSpan.FromSeconds(5)));

        Assert.Equal(".\\SQLEXPRESS", probe.DataSource);
        Assert.Equal("FreightPlatformDb", probe.InitialCatalog);
        Assert.True(probe.IntegratedSecurity);
        Assert.True(probe.TrustServerCertificate);
    }
}
