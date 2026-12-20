namespace Notifications.Application.Contracts;

public interface INotificationRetentionService
{
    /// <summary>
    /// Removes read notifications older than <paramref name="retentionDays"/>.
    /// </summary>
    Task<int> CleanupAsync(
        int retentionDays,
        CancellationToken cancellationToken = default);
}
