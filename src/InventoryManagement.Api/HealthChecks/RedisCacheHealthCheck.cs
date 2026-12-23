using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace InventoryManagement.Api.HealthChecks;

/// <summary>
/// Probes the configured Redis distributed cache with a short-lived key.
/// A Redis outage is reported as <see cref="HealthStatus.Degraded"/> rather
/// than <see cref="HealthStatus.Unhealthy"/> because the API treats cache
/// failures as misses and keeps serving requests from SQL Server.
/// </summary>
public sealed class RedisCacheHealthCheck(
    IDistributedCache cache) : IHealthCheck
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var key = $"health:probe:{Guid.NewGuid():N}";

        using var timeoutSource =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(ProbeTimeout);

        var probeToken = timeoutSource.Token;

        try
        {
            // WaitAsync enforces the probe deadline even when the underlying
            // cache provider ignores cancellation while connecting.
            await cache.SetAsync(
                    key,
                    [1],
                    new DistributedCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(10)
                    },
                    probeToken)
                .WaitAsync(probeToken);

            var value = await cache.GetAsync(key, probeToken)
                .WaitAsync(probeToken);

            await cache.RemoveAsync(key, probeToken)
                .WaitAsync(probeToken);

            return value is { Length: > 0 }
                ? HealthCheckResult.Healthy("Redis cache is reachable.")
                : HealthCheckResult.Degraded(
                    "Redis cache did not return the probe value.");
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException exception)
        {
            return HealthCheckResult.Degraded(
                "Redis cache probe timed out.",
                exception);
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Degraded(
                "Redis cache is not reachable.",
                exception);
        }
    }
}
