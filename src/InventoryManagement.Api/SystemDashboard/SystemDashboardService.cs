using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using InventoryManagement.Api.BackgroundServices;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace InventoryManagement.Api.SystemDashboard;

/// <summary>
/// Builds a sanitized snapshot of the API host, its health checks, and the
/// connections and runtime configuration that support it. Secrets and raw
/// connection strings are never included in the response.
/// </summary>
public sealed class SystemDashboardService(
    IConfiguration configuration,
    IHostEnvironment environment,
    HealthCheckService healthCheckService)
{
    private const int DefaultTokenMinutes = 15;
    private const int MaximumTokenMinutes = 60;

    public async Task<SystemDashboardResponse> GetAsync(
        CancellationToken cancellationToken = default)
    {
        var report = await healthCheckService.CheckHealthAsync(
            registration => registration.Tags.Contains("ready"),
            cancellationToken);

        var checks = report.Entries
            .OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new SystemHealthCheckInfo(
                entry.Key,
                entry.Value.Status.ToString(),
                entry.Value.Description,
                Math.Round(entry.Value.Duration.TotalMilliseconds, 1)))
            .ToArray();

        var redisConnectionString = configuration["Redis:ConnectionString"];
        var redisConfigured = !string.IsNullOrWhiteSpace(redisConnectionString);

        var sqlEntry = FindEntry(report, "sqlserver");
        var databaseConnection = ReadDatabaseConnection(configuration);
        var databaseStatus = sqlEntry?.Status ?? HealthStatus.Unhealthy;

        var database = new SystemDatabaseInfo(
            Provider: "SQL Server",
            Configured: databaseConnection.Configured,
            Server: databaseConnection.Server,
            Database: databaseConnection.Database,
            Authentication: databaseConnection.Authentication,
            Status: databaseStatus.ToString(),
            LatencyMs: sqlEntry is null
                ? null
                : Math.Round(sqlEntry.Value.Duration.TotalMilliseconds, 1),
            Description: sqlEntry?.Description
                ?? "The SQL Server health check is not registered.");

        var redisEntry = FindEntry(report, "redis");
        var cacheStatus = redisConfigured
            ? redisEntry?.Status ?? HealthStatus.Unhealthy
            : HealthStatus.Healthy;

        var cache = new SystemCacheInfo(
            Provider: redisConfigured ? "Redis" : "InMemory",
            Mode: redisConfigured
                ? "Redis distributed cache"
                : "Process-local in-memory cache",
            Configured: redisConfigured,
            Endpoint: redisConfigured
                ? ReadRedisEndpoint(redisConnectionString)
                : null,
            Status: cacheStatus.ToString(),
            LatencyMs: redisConfigured && redisEntry is not null
                ? Math.Round(redisEntry.Value.Duration.TotalMilliseconds, 1)
                : null,
            FailureBehavior:
                "Cache failures are logged and treated as misses; requests continue using SQL Server.",
            Description: redisConfigured
                ? redisEntry?.Description ?? "The Redis health check is not registered."
                : "No Redis connection string is configured. The API uses an in-memory cache.");

        var realtime = new SystemRealtimeInfo(
            HubPath: "/hubs/notifications",
            Backplane: redisConfigured ? "Redis" : "None",
            ScaleOutEnabled: redisConfigured,
            ChannelPrefix: redisConfigured ? "InventoryManagement" : null,
            Status: cacheStatus.ToString(),
            Description: redisConfigured
                ? "SignalR is configured to fan out notifications across API replicas through Redis."
                : "SignalR is running in single-instance mode with an in-memory backplane.");

        var swaggerEnabled = environment.IsDevelopment();
        var dataProtectionPath = configuration["DataProtection:KeysPath"];
        var persistentDataProtection = !string.IsNullOrWhiteSpace(dataProtectionPath);

        var security = new SystemSecurityInfo(
            Authentication: "JWT Bearer",
            AccessTokenLifetimeMinutes: ReadAccessTokenLifetimeMinutes(configuration),
            CorsAllowedOrigins: ReadStringArray(configuration, "Cors:AllowedOrigins"),
            RateLimiting: new SystemRateLimitInfo(
                Enabled: true,
                GlobalPermitLimit: 120,
                GlobalWindowSeconds: 60,
                AuthPermitLimit: 10,
                AuthWindowSeconds: 60),
            HttpsRedirectionEnabled: true,
            HstsEnabled: !environment.IsDevelopment(),
            SecurityHeadersEnabled: true,
            ForwardedHeaders: new SystemForwardedHeadersInfo(
                ReadStringArray(configuration, "ReverseProxy:KnownProxies"),
                ReadStringArray(configuration, "ReverseProxy:KnownNetworks")),
            DataProtection: new SystemDataProtectionInfo(
                PersistentKeyRing: persistentDataProtection,
                KeyStorage: persistentDataProtection
                    ? "File system"
                    : "Default (ephemeral)"),
            SwaggerEnabled: swaggerEnabled);

        var retentionDays =
            NotificationCleanupBackgroundService.ReadRetentionDays(configuration);

        var services = new List<SystemServiceInfo>
        {
            new(
                "api",
                "API Host",
                "Core",
                "Healthy",
                "ASP.NET Core Web API is accepting requests."),
            new(
                "sqlserver",
                "SQL Server",
                "Data",
                database.Status,
                database.Description ?? "SQL Server health status is unavailable."),
            new(
                "cache",
                redisConfigured ? "Redis Cache" : "In-Memory Cache",
                "Caching",
                cache.Status,
                cache.Description),
            new(
                "signalr",
                "SignalR Realtime",
                "Realtime",
                realtime.Status,
                realtime.Description),
            new(
                "notifications-cleanup",
                "Notification Cleanup",
                "Background",
                "Configured",
                $"Runs daily; read notifications older than {retentionDays} days are removed."),
            new(
                "data-protection",
                "Data Protection Keys",
                "Security",
                persistentDataProtection ? "Configured" : "Ephemeral",
                persistentDataProtection
                    ? "Keys are persisted to the configured shared directory."
                    : "Keys use the default process-local storage and are not shared between replicas."),
            new(
                "swagger",
                "Swagger UI",
                "Documentation",
                swaggerEnabled ? "Enabled" : "Disabled",
                swaggerEnabled
                    ? "Swagger is available in the Development environment."
                    : "Swagger is disabled outside Development.")
        };

        var application = ReadApplicationInfo(environment, swaggerEnabled);

        return new SystemDashboardResponse(
            GeneratedAtUtc: DateTimeOffset.UtcNow,
            OverallStatus: report.Status.ToString(),
            Application: application,
            Health: new SystemHealthInfo(
                Status: report.Status.ToString(),
                DurationMs: Math.Round(report.TotalDuration.TotalMilliseconds, 1),
                Checks: checks),
            Database: database,
            Cache: cache,
            Realtime: realtime,
            Security: security,
            Services: services);
    }

    private static SystemApplicationInfo ReadApplicationInfo(
        IHostEnvironment environment,
        bool swaggerEnabled)
    {
        var assembly = typeof(SystemDashboardService).Assembly;
        var version =
            assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace(version))
        {
            version = version.Split('+', 2)[0];
        }
        else
        {
            version = assembly.GetName().Version?.ToString() ?? "Unknown";
        }

        return new SystemApplicationInfo(
            Name: assembly.GetName().Name ?? "InventoryManagement.Api",
            Version: version,
            Environment: environment.EnvironmentName,
            Runtime: RuntimeInformation.FrameworkDescription,
            OperatingSystem: RuntimeInformation.OSDescription,
            UptimeSeconds: ReadUptimeSeconds(),
            SwaggerEnabled: swaggerEnabled);
    }

    private static DatabaseConnectionDetails ReadDatabaseConnection(
        IConfiguration configuration)
    {
        var connectionString =
            configuration.GetConnectionString("InventoryManagement");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return new DatabaseConnectionDetails(
                Configured: false,
                Server: "Not configured",
                Database: "Not configured",
                Authentication: "Not configured");
        }

        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString);

            var authentication = builder.IntegratedSecurity
                ? "Windows Integrated"
                : builder.Authentication != SqlAuthenticationMethod.NotSpecified
                    ? builder.Authentication.ToString()
                    : !string.IsNullOrWhiteSpace(builder.UserID)
                        ? "SQL Server Authentication"
                        : "Not specified";

            return new DatabaseConnectionDetails(
                Configured: true,
                Server: string.IsNullOrWhiteSpace(builder.DataSource)
                    ? "Not specified"
                    : builder.DataSource,
                Database: string.IsNullOrWhiteSpace(builder.InitialCatalog)
                    ? "Not specified"
                    : builder.InitialCatalog,
                Authentication: authentication);
        }
        catch (Exception)
        {
            return new DatabaseConnectionDetails(
                Configured: true,
                Server: "Configured (unparsed)",
                Database: "Configured (unparsed)",
                Authentication: "Not specified");
        }
    }

    private static string? ReadRedisEndpoint(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return null;
        }

        try
        {
            var options = ConfigurationOptions.Parse(connectionString);
            var endpoint = options.EndPoints.FirstOrDefault()?.ToString();

            return string.IsNullOrWhiteSpace(endpoint)
                ? "Not specified"
                : endpoint;
        }
        catch (Exception)
        {
            return "Configured (unparsed)";
        }
    }

    private static IReadOnlyList<string> ReadStringArray(
        IConfiguration configuration,
        string key)
    {
        return configuration
            .GetSection(key)
            .Get<string[]>()?
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? [];
    }

    private static int ReadAccessTokenLifetimeMinutes(
        IConfiguration configuration)
    {
        var configured = configuration["Jwt:AccessTokenMinutes"];

        if (string.IsNullOrWhiteSpace(configured))
        {
            return DefaultTokenMinutes;
        }

        return int.TryParse(
            configured,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var minutes) &&
            minutes > 0 &&
            minutes <= MaximumTokenMinutes
                ? minutes
                : DefaultTokenMinutes;
    }

    private static long? ReadUptimeSeconds()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            var elapsed = DateTime.UtcNow - process.StartTime.ToUniversalTime();

            return elapsed < TimeSpan.Zero
                ? null
                : (long)Math.Round(elapsed.TotalSeconds);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static HealthReportEntry? FindEntry(
        HealthReport report,
        string name)
    {
        return report.Entries.TryGetValue(name, out var entry)
            ? entry
            : null;
    }

    private sealed record DatabaseConnectionDetails(
        bool Configured,
        string Server,
        string Database,
        string Authentication);
}
