using Inventory.Application.Contracts;
using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Domain.Enums;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Translates committed inventory stock events into targeted in-app
/// notifications.
///
/// Stock warnings and adjustments reach active employees whose user account
/// currently holds inventory stock read permission. Transfers reach active
/// stock readers who may also issue or receive stock. Inventory data is shared,
/// so no department filter applies; missing permissions, inactive employees or
/// users, and the employee who performed the action are never notified.
/// </summary>
public sealed class InventoryNotificationDispatcher(
    INotificationService notificationService,
    NotificationRecipientDirectory? recipientDirectory = null,
    ILogger<InventoryNotificationDispatcher>? logger = null)
    : IInventoryNotificationSink
{
    public const string InventoryStockRoute = "/inventory/stock";

    public async Task NotifyAsync(
        InventoryNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (recipientDirectory is null)
            return;

        IReadOnlyList<Guid> recipientEmployeeIds;

        switch (notification.Kind)
        {
            case InventoryNotificationKind.LowStock:
            case InventoryNotificationKind.OutOfStock:
            case InventoryNotificationKind.StockAdjustmentCompleted:
                recipientEmployeeIds =
                    await recipientDirectory.GetInventoryStockReadersAsync(
                        cancellationToken);
                break;

            case InventoryNotificationKind.StockTransferCompleted:
                recipientEmployeeIds =
                    await recipientDirectory.GetInventoryTransferRecipientsAsync(
                        cancellationToken);
                break;

            default:
                return;
        }

        var copy = GetCopy(notification);

        foreach (var recipientEmployeeId in recipientEmployeeIds.Distinct())
        {
            await NotifyCoreAsync(
                recipientEmployeeId,
                notification.ActorEmployeeId,
                copy,
                cancellationToken);
        }
    }

    private async Task NotifyCoreAsync(
        Guid recipientEmployeeId,
        Guid actorEmployeeId,
        NotificationCopy copy,
        CancellationToken cancellationToken)
    {
        // Never notify the person who performed the action.
        if (recipientEmployeeId == Guid.Empty ||
            recipientEmployeeId == actorEmployeeId)
        {
            return;
        }

        try
        {
            await notificationService.CreateAsync(
                new NotificationMessage(
                    recipientEmployeeId,
                    DepartmentId: null,
                    copy.Type,
                    copy.Severity,
                    copy.Title,
                    copy.Message,
                    InventoryStockRoute,
                    copy.DeduplicationKey),
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // The stock change is already committed. Notification delivery
            // must never turn a successful operation into an error.
            logger?.LogWarning(
                exception,
                "Failed to create {NotificationType} notification for employee {EmployeeId}.",
                copy.Type,
                recipientEmployeeId);
        }
    }

    private static NotificationCopy GetCopy(InventoryNotification notification)
    {
        var eventKey = notification.EventId == Guid.Empty
            ? "none"
            : notification.EventId.ToString("N");
        var itemKey = $"inventory:stock:{notification.InventoryItemId:N}";
        var itemLabel = $"{notification.ItemCode} ({notification.ItemName})";

        return notification.Kind switch
        {
            InventoryNotificationKind.LowStock => new NotificationCopy(
                NotificationType.InventoryLowStock,
                NotificationSeverity.Standard,
                "Low stock warning",
                $"Inventory item {itemLabel} is low on stock: " +
                $"{notification.QuantityOnHand ?? 0m} remaining, " +
                $"reorder level {notification.ReorderLevel ?? 0m}.",
                $"{itemKey}:low-stock:{eventKey}"),

            InventoryNotificationKind.OutOfStock => new NotificationCopy(
                NotificationType.InventoryOutOfStock,
                NotificationSeverity.Critical,
                "Out of stock warning",
                $"Inventory item {itemLabel} is out of stock: " +
                $"{notification.QuantityOnHand ?? 0m} remaining, " +
                $"reorder level {notification.ReorderLevel ?? 0m}.",
                $"{itemKey}:out-of-stock:{eventKey}"),

            InventoryNotificationKind.StockTransferCompleted => new NotificationCopy(
                NotificationType.InventoryStockTransferCompleted,
                NotificationSeverity.Standard,
                "Stock transfer completed",
                BuildTransferMessage(notification, itemLabel),
                $"{itemKey}:transfer:{eventKey}"),

            InventoryNotificationKind.StockAdjustmentCompleted => new NotificationCopy(
                NotificationType.InventoryStockAdjustmentCompleted,
                NotificationSeverity.Standard,
                "Stock adjustment completed",
                BuildAdjustmentMessage(notification, itemLabel),
                $"{itemKey}:adjustment:{eventKey}"),

            _ => throw new ArgumentOutOfRangeException(
                nameof(notification),
                notification.Kind,
                "Unsupported inventory notification kind.")
        };
    }

    private static string BuildTransferMessage(
        InventoryNotification notification,
        string itemLabel)
    {
        var source = string.IsNullOrWhiteSpace(notification.SourceLocation)
            ? "the source location"
            : notification.SourceLocation.Trim();
        var destination = string.IsNullOrWhiteSpace(notification.DestinationLocation)
            ? "the destination location"
            : notification.DestinationLocation.Trim();
        var reference = string.IsNullOrWhiteSpace(notification.ReferenceNumber)
            ? string.Empty
            : $" Reference: {notification.ReferenceNumber.Trim()}.";

        return $"Stock transfer completed for {itemLabel}: " +
            $"{notification.QuantityChanged ?? 0m} moved from {source} to " +
            $"{destination}.{reference}";
    }

    private static string BuildAdjustmentMessage(
        InventoryNotification notification,
        string itemLabel)
    {
        var location = string.IsNullOrWhiteSpace(notification.StorageLocation)
            ? "the storage location"
            : notification.StorageLocation.Trim();
        var detail = string.IsNullOrWhiteSpace(notification.Detail)
            ? string.Empty
            : $" Remarks: {notification.Detail.Trim()}.";

        return $"Stock adjustment completed for {itemLabel} at {location}: " +
            $"quantity changed from {notification.PreviousQuantity ?? 0m} to " +
            $"{notification.NewQuantity ?? 0m}.{detail}";
    }

    private sealed record NotificationCopy(
        NotificationType Type,
        NotificationSeverity Severity,
        string Title,
        string Message,
        string DeduplicationKey);
}
