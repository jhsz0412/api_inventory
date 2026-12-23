using InventoryManagement.Api.Caching;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;

namespace InventoryManagement.UnitTests.Caching;

public class DistributedCacheServiceTests
{
    [Fact]
    public async Task GetOrCreateAsync_CachesValue_AndSkipsFactoryOnSecondCall()
    {
        // Arrange
        var service = CreateService(new InMemoryDistributedCache());
        var factoryCalls = 0;

        Task<CachedValue> Factory(CancellationToken _)
        {
            factoryCalls++;
            return Task.FromResult(new CachedValue("alpha", 7));
        }

        // Act
        var first = await service.GetOrCreateAsync(
            "test:key",
            Factory,
            TimeSpan.FromMinutes(1));

        var second = await service.GetOrCreateAsync(
            "test:key",
            Factory,
            TimeSpan.FromMinutes(1));

        // Assert
        Assert.Equal(1, factoryCalls);
        Assert.Equal(new CachedValue("alpha", 7), first);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task RemoveAsync_EvictsCachedValue()
    {
        // Arrange
        var service = CreateService(new InMemoryDistributedCache());

        // Act
        await service.SetAsync(
            "test:key",
            new CachedValue("beta", 3),
            TimeSpan.FromMinutes(1));

        var beforeRemoval = await service.GetAsync<CachedValue>("test:key");

        await service.RemoveAsync("test:key");

        var afterRemoval = await service.GetAsync<CachedValue>("test:key");

        // Assert
        Assert.NotNull(beforeRemoval);
        Assert.Null(afterRemoval);
    }

    [Fact]
    public async Task GetOrCreateAsync_FallsBackToFactory_WhenCacheFails()
    {
        // Arrange
        var service = CreateService(new ThrowingDistributedCache());
        var factoryCalls = 0;

        // Act
        var result = await service.GetOrCreateAsync(
            "test:key",
            _ =>
            {
                factoryCalls++;
                return Task.FromResult(new CachedValue("gamma", 9));
            },
            TimeSpan.FromMinutes(1));

        // Assert
        Assert.Equal(new CachedValue("gamma", 9), result);
        Assert.Equal(1, factoryCalls);
    }

    private static DistributedCacheService CreateService(IDistributedCache cache) =>
        new(cache, NullLogger<DistributedCacheService>.Instance);

    private sealed record CachedValue(string Name, int Count);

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
