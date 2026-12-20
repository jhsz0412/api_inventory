using Notifications.Application.Contracts;

namespace InventoryManagement.Api.BackgroundServices;

/// <summary>
/// Lightweight retention job. Removes read notifications older than the
/// configured window (clamped to 30-60 days) once per day.
/// </summary>
public sealed class NotificationCleanupBackgroundService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<NotificationCleanupBackgroundService> logger) : BackgroundService
{
    public const int DefaultRetentionDays = 45;
    public const int MinimumRetentionDays = 30;
    public const int MaximumRetentionDays = 60;

    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var retentionDays = ReadRetentionDays(configuration);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var retentionService =
                    scope.ServiceProvider.GetRequiredService<INotificationRetentionService>();

                var removed = await retentionService.CleanupAsync(
                    retentionDays, stoppingToken);

                if (removed > 0)
                {
                    logger.LogInformation(
                        "Retention cleanup removed {Count} read notifications older than {Days} days.",
                        removed,
                        retentionDays);
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "Notification retention cleanup failed.");
            }

            try
            {
                await Task.Delay(CleanupInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public static int ReadRetentionDays(IConfiguration configuration)
    {
        var configured = configuration["Notifications:RetentionDays"];

        if (!int.TryParse(configured, out var days))
            return DefaultRetentionDays;

        return Math.Clamp(days, MinimumRetentionDays, MaximumRetentionDays);
    }
}
