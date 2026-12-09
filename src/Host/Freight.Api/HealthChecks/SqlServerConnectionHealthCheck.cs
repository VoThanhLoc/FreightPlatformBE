using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Freight.Api.HealthChecks;

/// <summary>
/// Readiness check: opens a real connection to the FreightPlatform database and executes <c>SELECT 1</c>.
/// Independent of any module DbContext, so it works before (and regardless of) module persistence.
/// The failure description is generic; the exception is attached for logging only and never written to the response.
/// </summary>
internal sealed class SqlServerConnectionHealthCheck(string connectionString, TimeSpan checkTimeout) : IHealthCheck
{
    private readonly string _probeConnectionString = CreateProbeConnectionString(connectionString, checkTimeout);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new SqlConnection(_probeConnectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            await command.ExecuteScalarAsync(cancellationToken);

            return HealthCheckResult.Healthy("SQL Server database is reachable.");
        }
        catch (SqlException exception)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "SQL Server database is not reachable.", exception);
        }
    }

    /// <summary>
    /// Derives the probe's connection string from the application's, so the probe reports quickly and accurately:
    /// <list type="bullet">
    /// <item><c>ConnectRetryCount = 0</c>: SqlClient otherwise retries "transient" login errors such as 4060
    /// (database does not exist / is offline) after a 10 s interval, which would exceed the check timeout.</item>
    /// <item><c>ConnectTimeout</c> below the check timeout, so SqlClient reports the real error instead of the check being cancelled.</item>
    /// <item><c>PoolBlockingPeriod = NeverBlock</c>: after a failure the pool would otherwise reject attempts for up to a minute,
    /// delaying detection of recovery.</item>
    /// </list>
    /// The application's own connections are not affected.
    /// </summary>
    internal static string CreateProbeConnectionString(string connectionString, TimeSpan checkTimeout)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var connectTimeoutSeconds = Math.Max(1, (int)checkTimeout.TotalSeconds - 1);
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            ConnectRetryCount = 0,
            PoolBlockingPeriod = PoolBlockingPeriod.NeverBlock,
        };
        builder.ConnectTimeout = Math.Min(builder.ConnectTimeout, connectTimeoutSeconds);

        return builder.ConnectionString;
    }
}
