namespace Freight.Api.IntegrationTests.SqlServer;

/// <summary>
/// A test that needs a real SQL Server. Opt-in: runs only when <c>FREIGHTPLATFORM_TEST_SQLSERVER</c> holds a server-level
/// connection string (no database), for example
/// <c>Server=.\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True</c>. Otherwise it is reported as skipped.
/// </summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public const string EnvironmentVariable = "FREIGHTPLATFORM_TEST_SQLSERVER";

    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariable)))
        {
            Skip = $"Real SQL Server tests are opt-in. Set {EnvironmentVariable} to a server connection string to run them.";
        }
    }

    public static string ServerConnectionString =>
        Environment.GetEnvironmentVariable(EnvironmentVariable)
        ?? throw new InvalidOperationException($"{EnvironmentVariable} is not set.");
}
