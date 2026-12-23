using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace InventoryManagement.Api.HealthChecks;

/// <summary>
/// Verifies that the SQL Server database used by every module can be reached
/// with a short <c>SELECT 1</c> probe.
/// </summary>
public sealed class SqlServerHealthCheck(
    IConfiguration configuration) : IHealthCheck
{
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var connectionString =
            configuration.GetConnectionString("InventoryManagement");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return HealthCheckResult.Unhealthy(
                "The database connection string is not configured.");
        }

        try
        {
            using var timeoutSource =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(CheckTimeout);

            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(timeoutSource.Token);

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            command.CommandTimeout = (int)CheckTimeout.TotalSeconds;

            await command.ExecuteScalarAsync(timeoutSource.Token);

            return HealthCheckResult.Healthy("SQL Server is reachable.");
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy(
                "SQL Server is not reachable.",
                exception);
        }
    }
}
