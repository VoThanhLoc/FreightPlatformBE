using Freight.Api.HealthChecks;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Freight.Api.Extensions;

/// <summary>
/// Liveness vs readiness:
/// <list type="bullet">
/// <item><c>/health</c> (liveness): the process is running and serving requests. Runs no checks and never touches the database,
/// so a database outage does not cause the orchestrator to restart healthy instances.</item>
/// <item><c>/health/ready</c> (readiness): dependencies are reachable; returns 503 when the database is unavailable.</item>
/// </list>
/// </summary>
public static class HealthCheckExtensions
{
    public const string ReadinessTag = "ready";
    public const string LivenessPath = "/health";
    public const string ReadinessPath = "/health/ready";

    private static readonly TimeSpan DatabaseCheckTimeout = TimeSpan.FromSeconds(5);

    public static IServiceCollection AddApiHealthChecks(this IServiceCollection services, string databaseConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseConnectionString);

        services.AddHealthChecks()
            .Add(new HealthCheckRegistration(
                name: "sqlserver",
                factory: _ => new SqlServerConnectionHealthCheck(databaseConnectionString, DatabaseCheckTimeout),
                failureStatus: HealthStatus.Unhealthy,
                tags: [ReadinessTag],
                timeout: DatabaseCheckTimeout));

        return services;
    }

    public static WebApplication MapApiHealthChecks(this WebApplication app)
    {
        // Probes are anonymous: orchestrators call them without credentials.
        app.MapHealthChecks(LivenessPath, new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks(ReadinessPath, new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadinessTag) }).AllowAnonymous();

        return app;
    }
}
