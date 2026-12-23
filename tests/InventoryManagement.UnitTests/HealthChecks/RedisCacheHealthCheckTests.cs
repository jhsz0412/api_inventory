using InventoryManagement.Api.HealthChecks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace InventoryManagement.UnitTests.HealthChecks;

public class RedisCacheHealthCheckTests
{
    [Fact]
    public async Task CheckHealthAsync_WorkingCache_ReturnsHealthy()
    {
        // Arrange
        var check = new RedisCacheHealthCheck(new InMemoryDistributedCache());

        // Act
        var result = await check.CheckHealthAsync(new HealthCheckContext());

        // Assert
        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_UnavailableCache_ReturnsDegraded()
    {
        // Arrange
        var check = new RedisCacheHealthCheck(new ThrowingDistributedCache());

        // Act
        var result = await check.CheckHealthAsync(new HealthCheckContext());

        // Assert
        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Equal("Redis cache is not reachable.", result.Description);
        Assert.NotNull(result.Exception);
    }

    private sealed class InMemoryDistributedCache : IDistributedCache
    {
        private readonly Dictionary<string, byte[]> _store = new();

        public byte[]? Get(string key) =>
            _store.TryGetValue(key, out var value) ? value : null;

        public Task<byte[]?> GetAsync(
            string key,
            CancellationToken token = default) =>
            Task.FromResult(Get(key));

        public void Set(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options) =>
            _store[key] = value;

        public Task SetAsync(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options,
            CancellationToken token = default)
        {
            Set(key, value, options);
            return Task.CompletedTask;
        }

        public void Refresh(string key)
        {
        }

        public Task RefreshAsync(
            string key,
            CancellationToken token = default) =>
            Task.CompletedTask;

        public void Remove(string key) => _store.Remove(key);

        public Task RemoveAsync(
            string key,
            CancellationToken token = default)
        {
            Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingDistributedCache : IDistributedCache
    {
        public byte[]? Get(string key) => throw Unavailable();

        public Task<byte[]?> GetAsync(
            string key,
            CancellationToken token = default) =>
            throw Unavailable();

        public void Set(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options) =>
            throw Unavailable();

        public Task SetAsync(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options,
            CancellationToken token = default) =>
            throw Unavailable();

        public void Refresh(string key) => throw Unavailable();

        public Task RefreshAsync(
            string key,
            CancellationToken token = default) =>
            throw Unavailable();

        public void Remove(string key) => throw Unavailable();

        public Task RemoveAsync(
            string key,
            CancellationToken token = default) =>
            throw Unavailable();

        private static InvalidOperationException Unavailable() =>
            new("The cache is unavailable.");
    }
}
