using Fulfillment.Application.Contracts;
using Requisitions.Application.Contracts;

namespace InventoryManagement.UnitTests.Notifications;

internal sealed class RecordingFulfillmentNotificationSink
    : IFulfillmentNotificationSink
{
    public List<FulfillmentNotification> Notifications { get; } = [];

    public int AttemptCount { get; private set; }

    public Exception? Failure { get; set; }

    public Task NotifyAsync(
        FulfillmentNotification notification,
        CancellationToken cancellationToken = default)
    {
        AttemptCount++;

        if (Failure is not null)
            throw Failure;

        Notifications.Add(notification);
        return Task.CompletedTask;
    }
}

internal sealed class RecordingRequisitionNotificationSink
    : IRequisitionFulfillmentNotificationSink
{
    public List<RequisitionFulfillmentNotification> Notifications { get; } = [];

    public int AttemptCount { get; private set; }

    public Exception? Failure { get; set; }

    public Task NotifyAsync(
        RequisitionFulfillmentNotification notification,
        CancellationToken cancellationToken = default)
    {
        AttemptCount++;

        if (Failure is not null)
            throw Failure;

        Notifications.Add(notification);
        return Task.CompletedTask;
    }
}
