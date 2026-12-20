using Notifications.Application.Contracts;

namespace Notifications.Application.Services;

public sealed class NotificationRetentionService(
    INotificationRepository repository,
    TimeProvider? timeProvider = null) : INotificationRetentionService
{
    private readonly TimeProvider _timeProvider =
        timeProvider ?? TimeProvider.System;

    public Task<int> CleanupAsync(
        int retentionDays,
        CancellationToken cancellationToken = default)
    {
        var days = Math.Max(1, retentionDays);
        var cutoffUtc = _timeProvider.GetUtcNow().UtcDateTime.AddDays(-days);

        return repository.DeleteReadOlderThanAsync(
            cutoffUtc, cancellationToken);
    }
}
