using BuildingBlocks.Application.Caching;
using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;

namespace InventoryManagement.Api.Caching;

/// <summary>
/// Stores cached values through <see cref="IDistributedCache"/> (Redis when
/// configured, otherwise in-memory). Cache failures are logged and treated as
/// cache misses so a cache outage never fails an API request.
/// </summary>
public sealed class DistributedCacheService(
    IDistributedCache cache,
    ILogger<DistributedCacheService> logger) : ICacheService
{
    private static readonly JsonSerializerOptions SerializerOptions =
        new(JsonSerializerDefaults.Web);

    public async Task<T?> GetAsync<T>(
        string key,
        CancellationToken cancellationToken = default)
        where T : class
    {
        try
        {
            var payload = await cache.GetAsync(key, cancellationToken);

            if (payload is null || payload.Length == 0)
            {
                return null;
            }

            return JsonSerializer.Deserialize<T>(payload, SerializerOptions);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Cache read failed for key {CacheKey}. Falling back to the source.",
                key);

            return null;
        }
    }

    public async Task SetAsync<T>(
        string key,
        T value,
        TimeSpan timeToLive,
        CancellationToken cancellationToken = default)
        where T : class
    {
        try
        {
            var payload = JsonSerializer.SerializeToUtf8Bytes(value, SerializerOptions);

            await cache.SetAsync(
                key,
                payload,
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = timeToLive
                },
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Cache write failed for key {CacheKey}.",
                key);
        }
    }

    public async Task RemoveAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await cache.RemoveAsync(key, cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Cache invalidation failed for key {CacheKey}.",
                key);
        }
    }

    public async Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan timeToLive,
        CancellationToken cancellationToken = default)
        where T : class
    {
        var cached = await GetAsync<T>(key, cancellationToken);

        if (cached is not null)
        {
            return cached;
        }

        var value = await factory(cancellationToken)
            ?? throw new InvalidOperationException("The cache factory returned null.");

        await SetAsync(key, value, timeToLive, cancellationToken);

        return value;
    }
}
