using System.Reflection;
using System.Text.Json;
using InventoryManagement.Api.SystemDashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace InventoryManagement.UnitTests.SystemDashboard;

public class SystemDashboardServiceTests
{
    [Fact]
    public async Task GetAsync_MissingConfiguration_ReportsUnconfiguredSafeDefaults()
    {
        var configuration = BuildConfiguration();
        var report = BuildReport(
            ("sqlserver", HealthStatus.Healthy, "SQL Server is reachable.", 4.2));
        var service = CreateService(configuration, report, "Production");

        var result = await service.GetAsync();

        Assert.Equal("Healthy", result.OverallStatus);
        Assert.False(result.Database.Configured);
        Assert.Equal("Not configured", result.Database.Server);
        Assert.Equal("Not configured", result.Database.Authentication);
        Assert.Equal("Healthy", result.Database.Status);
        Assert.Equal(4.2, result.Database.LatencyMs);

        Assert.Equal("InMemory", result.Cache.Provider);
        Assert.False(result.Cache.Configured);
        Assert.Null(result.Cache.Endpoint);
        Assert.Equal("Healthy", result.Cache.Status);

        Assert.Equal("None", result.Realtime.Backplane);
        Assert.False(result.Realtime.ScaleOutEnabled);
        Assert.Equal("Healthy", result.Realtime.Status);

        Assert.Equal(15, result.Security.AccessTokenLifetimeMinutes);
        Assert.True(result.Security.HstsEnabled);
        Assert.False(result.Security.SwaggerEnabled);
        Assert.False(result.Security.DataProtection.PersistentKeyRing);
        Assert.Equal("Default (ephemeral)", result.Security.DataProtection.KeyStorage);
        Assert.Empty(result.Security.CorsAllowedOrigins);
        Assert.Empty(result.Security.ForwardedHeaders.KnownProxies);
        Assert.Contains(result.Services, serviceInfo =>
            serviceInfo.Key == "cache" &&
            serviceInfo.Name == "In-Memory Cache");
    }

    [Fact]
    public async Task GetAsync_WithConfiguredSecrets_DoesNotExposeSecrets()
    {
        const string databasePassword = "SuperSecretDbPassword!";
        const string redisPassword = "SuperSecretRedisPassword";
        const string connectionString =
            $"Server=db.internal;Database=InventoryDb;User Id=sa;Password={databasePassword};TrustServerCertificate=True";
        const string redisConnectionString =
            $"redis.internal:6380,password={redisPassword},ssl=false";

        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["ConnectionStrings:InventoryManagement"] = connectionString,
            ["Redis:ConnectionString"] = redisConnectionString,
            ["Jwt:AccessTokenMinutes"] = "30",
            ["Cors:AllowedOrigins:0"] = "https://inventory.example.com",
            ["ReverseProxy:KnownProxies:0"] = "10.0.0.10",
            ["ReverseProxy:KnownNetworks:0"] = "172.28.0.0/16",
            ["DataProtection:KeysPath"] = "C:\\keys"
        });

        var report = BuildReport(
            ("sqlserver", HealthStatus.Healthy, "SQL Server is reachable.", 5.1),
            ("redis", HealthStatus.Healthy, "Redis cache is reachable.", 1.3));

        var service = CreateService(configuration, report, "Development");

        var result = await service.GetAsync();
        var json = JsonSerializer.Serialize(
            result,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.DoesNotContain(databasePassword, json, StringComparison.Ordinal);
        Assert.DoesNotContain(redisPassword, json, StringComparison.Ordinal);
        Assert.DoesNotContain("Password=", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("User Id=", json, StringComparison.OrdinalIgnoreCase);

        Assert.True(result.Database.Configured);
        Assert.Equal("db.internal", result.Database.Server);
        Assert.Equal("InventoryDb", result.Database.Database);
        Assert.Equal("SQL Server Authentication", result.Database.Authentication);

        Assert.Equal("Redis", result.Cache.Provider);
        Assert.True(result.Cache.Configured);
        Assert.NotNull(result.Cache.Endpoint);
        Assert.Contains("redis.internal", result.Cache.Endpoint);
        Assert.Equal("Healthy", result.Cache.Status);

        Assert.Equal("Redis", result.Realtime.Backplane);
        Assert.True(result.Realtime.ScaleOutEnabled);
        Assert.Equal("InventoryManagement", result.Realtime.ChannelPrefix);

        Assert.Equal(30, result.Security.AccessTokenLifetimeMinutes);
        Assert.Contains("https://inventory.example.com", result.Security.CorsAllowedOrigins);
        Assert.Contains("10.0.0.10", result.Security.ForwardedHeaders.KnownProxies);
        Assert.Contains("172.28.0.0/16", result.Security.ForwardedHeaders.KnownNetworks);
        Assert.True(result.Security.DataProtection.PersistentKeyRing);
        Assert.Equal("File system", result.Security.DataProtection.KeyStorage);
        Assert.False(result.Security.HstsEnabled);
        Assert.True(result.Security.SwaggerEnabled);
    }

    [Fact]
    public async Task GetAsync_DegradedRedis_KeepsOverallAndRealtimeDegraded()
    {
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["Redis:ConnectionString"] = "redis.internal:6379"
        });

        var report = BuildReport(
            ("sqlserver", HealthStatus.Healthy, "SQL Server is reachable.", 4.0),
            ("redis", HealthStatus.Degraded, "Redis cache probe timed out.", 3004.0));

        var service = CreateService(configuration, report, "Production");

        var result = await service.GetAsync();

        Assert.Equal("Degraded", result.OverallStatus);
        Assert.Equal("Healthy", result.Database.Status);
        Assert.Equal("Degraded", result.Cache.Status);
        Assert.Equal(3004.0, result.Cache.LatencyMs);
        Assert.Equal("Degraded", result.Realtime.Status);
        Assert.Equal("Degraded", result.Health.Status);
        Assert.Contains(result.Health.Checks, check =>
            check.Name == "redis" &&
            check.Status == "Degraded" &&
            check.Description == "Redis cache probe timed out.");
    }

    [Theory]
    [InlineData(null, 15)]
    [InlineData("", 15)]
    [InlineData("30", 30)]
    [InlineData("0", 15)]
    [InlineData("61", 15)]
    [InlineData("not-a-number", 15)]
    public async Task GetAsync_InvalidTokenLifetime_FallsBackToSafeDefault(
        string? configuredMinutes,
        int expectedMinutes)
    {
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["Jwt:AccessTokenMinutes"] = configuredMinutes
        });

        var report = BuildReport(
            ("sqlserver", HealthStatus.Healthy, "SQL Server is reachable.", 1.0));

        var service = CreateService(configuration, report, "Production");

        var result = await service.GetAsync();

        Assert.Equal(
            expectedMinutes,
            result.Security.AccessTokenLifetimeMinutes);
    }

    [Fact]
    public void Controller_RequiresSystemDashboardReadPermission()
    {
        var authorize = typeof(SystemDashboardController)
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(
            "permission:system.dashboard.read",
            authorize.Policy);
    }

    private static SystemDashboardService CreateService(
        IConfiguration configuration,
        HealthReport report,
        string environmentName)
    {
        return new SystemDashboardService(
            configuration,
            new FakeHostEnvironment(environmentName),
            new StubHealthCheckService(report));
    }

    private static IConfiguration BuildConfiguration(
        Dictionary<string, string?>? values = null)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values ?? [])
            .Build();
    }

    private static HealthReport BuildReport(
        params (string Name, HealthStatus Status, string Description, double DurationMs)[] entries)
    {
        var reportEntries = entries.ToDictionary(
            entry => entry.Name,
            entry => new HealthReportEntry(
                entry.Status,
                entry.Description,
                TimeSpan.FromMilliseconds(entry.DurationMs),
                exception: null,
                data: null));

        return new HealthReport(
            reportEntries,
            TimeSpan.FromMilliseconds(12.5));
    }

    private sealed class StubHealthCheckService(HealthReport report)
        : HealthCheckService
    {
        public override Task<HealthReport> CheckHealthAsync(
            Func<HealthCheckRegistration, bool>? predicate,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(report);
        }
    }

    private sealed class FakeHostEnvironment(string environmentName)
        : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "InventoryManagement.Api";

        public string ContentRootPath { get; set; } = "C:\\app";

        public IFileProvider ContentRootFileProvider { get; set; } =
            new NullFileProvider();
    }
}
