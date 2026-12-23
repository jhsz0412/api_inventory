namespace InventoryManagement.Api.SystemDashboard;

public sealed record SystemDashboardResponse(
    DateTimeOffset GeneratedAtUtc,
    string OverallStatus,
    SystemApplicationInfo Application,
    SystemHealthInfo Health,
    SystemDatabaseInfo Database,
    SystemCacheInfo Cache,
    SystemRealtimeInfo Realtime,
    SystemSecurityInfo Security,
    IReadOnlyList<SystemServiceInfo> Services);

public sealed record SystemApplicationInfo(
    string Name,
    string Version,
    string Environment,
    string Runtime,
    string OperatingSystem,
    long? UptimeSeconds,
    bool SwaggerEnabled);

public sealed record SystemHealthInfo(
    string Status,
    double DurationMs,
    IReadOnlyList<SystemHealthCheckInfo> Checks);

public sealed record SystemHealthCheckInfo(
    string Name,
    string Status,
    string? Description,
    double DurationMs);

public sealed record SystemDatabaseInfo(
    string Provider,
    bool Configured,
    string Server,
    string Database,
    string Authentication,
    string Status,
    double? LatencyMs,
    string? Description);

public sealed record SystemCacheInfo(
    string Provider,
    string Mode,
    bool Configured,
    string? Endpoint,
    string Status,
    double? LatencyMs,
    string FailureBehavior,
    string Description);

public sealed record SystemRealtimeInfo(
    string HubPath,
    string Backplane,
    bool ScaleOutEnabled,
    string? ChannelPrefix,
    string Status,
    string Description);

public sealed record SystemSecurityInfo(
    string Authentication,
    int AccessTokenLifetimeMinutes,
    IReadOnlyList<string> CorsAllowedOrigins,
    SystemRateLimitInfo RateLimiting,
    bool HttpsRedirectionEnabled,
    bool HstsEnabled,
    bool SecurityHeadersEnabled,
    SystemForwardedHeadersInfo ForwardedHeaders,
    SystemDataProtectionInfo DataProtection,
    bool SwaggerEnabled);

public sealed record SystemRateLimitInfo(
    bool Enabled,
    int GlobalPermitLimit,
    int GlobalWindowSeconds,
    int AuthPermitLimit,
    int AuthWindowSeconds);

public sealed record SystemForwardedHeadersInfo(
    IReadOnlyList<string> KnownProxies,
    IReadOnlyList<string> KnownNetworks);

public sealed record SystemDataProtectionInfo(
    bool PersistentKeyRing,
    string KeyStorage);

public sealed record SystemServiceInfo(
    string Key,
    string Name,
    string Category,
    string Status,
    string Description);
