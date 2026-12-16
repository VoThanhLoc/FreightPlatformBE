using Microsoft.Data.SqlClient;

namespace Freight.Api.IntegrationTests.SqlServer;

/// <summary>
/// A <see cref="SqlServerFactAttribute"/> test that also reads SQL Server's plan cache (<c>sys.dm_exec_query_stats</c>,
/// <c>sys.dm_exec_query_plan</c>, <c>sys.dm_exec_plan_attributes</c>). That needs a server-level permission:
/// <c>VIEW SERVER STATE</c> on SQL Server 2019, <c>VIEW SERVER PERFORMANCE STATE</c> (or <c>VIEW SERVER STATE</c>, which
/// implies it) on SQL Server 2022 and later. When the login of <see cref="SqlServerFactAttribute.EnvironmentVariable"/>
/// does not hold it, the test is reported as skipped with that reason instead of failing on a permission error that
/// would look like a bad plan. Only a confirmed missing permission skips: if the server cannot be reached the test runs
/// and fails like every other SQL Server test.
/// </summary>
public sealed class SqlServerPlanCacheFactAttribute : FactAttribute
{
    private static readonly Lazy<string?> MissingPermission = new(FindMissingPermission);

    public SqlServerPlanCacheFactAttribute()
    {
        var connectionString = Environment.GetEnvironmentVariable(SqlServerFactAttribute.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Skip = $"Real SQL Server tests are opt-in. Set {SqlServerFactAttribute.EnvironmentVariable} to a server connection string to run them.";
        }
        else if (MissingPermission.Value is { } reason)
        {
            Skip = reason;
        }
    }

    private static string? FindMissingPermission()
    {
        const string Check = """
            SELECT CASE
                WHEN HAS_PERMS_BY_NAME(NULL, NULL, 'VIEW SERVER STATE') = 1 THEN 1
                WHEN CAST(SERVERPROPERTY('ProductMajorVersion') AS int) >= 16
                     AND HAS_PERMS_BY_NAME(NULL, NULL, 'VIEW SERVER PERFORMANCE STATE') = 1 THEN 1
                ELSE 0 END
            """;
        try
        {
            using var connection = new SqlConnection(SqlServerFactAttribute.ServerConnectionString);
            connection.Open();
            using var command = new SqlCommand(Check, connection);
            return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) == 1
                ? null
                : $"The login in {SqlServerFactAttribute.EnvironmentVariable} cannot read the plan cache: it needs VIEW SERVER STATE "
                  + "(SQL Server 2019) or VIEW SERVER PERFORMANCE STATE (SQL Server 2022 and later). The execution-plan assertions "
                  + "were not run; every other SQL Server test still runs.";
        }
        catch (SqlException)
        {
            // Unreachable server or similar: not a permission finding. Let the test run and report the real failure.
            return null;
        }
    }
}
