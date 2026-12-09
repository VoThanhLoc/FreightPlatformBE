using Microsoft.Extensions.Configuration;

namespace BuildingBlocks.Infrastructure.Persistence;

/// <summary>Names of configured connection strings and safe access to them.</summary>
public static class ConnectionStrings
{
    /// <summary>
    /// The single FreightPlatform SQL Server database shared by all modules (each in its own schema).
    /// Configuration key: <c>ConnectionStrings:FreightPlatformDb</c>; environment variable: <c>ConnectionStrings__FreightPlatformDb</c>.
    /// </summary>
    public const string FreightPlatformDb = "FreightPlatformDb";

    /// <summary>Returns the named connection string, failing fast at startup when it is missing or empty.</summary>
    /// <exception cref="InvalidOperationException">Thrown when the connection string is not configured.</exception>
    public static string GetRequiredConnectionString(this IConfiguration configuration, string name)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var connectionString = configuration.GetConnectionString(name);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{name}' is not configured. Set 'ConnectionStrings:{name}' via user secrets or " +
                $"appsettings.Development.json in development, or the 'ConnectionStrings__{name}' environment variable / a secret store elsewhere.");
        }

        return connectionString;
    }
}
