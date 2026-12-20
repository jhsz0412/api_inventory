namespace Delivery.Application.Contracts;

/// <summary>
/// Delivery lifecycle moments that are worth telling a person about. Routine
/// preparation edits stay silent unless they start preparation, and every
/// event is raised only after the delivery state has been committed.
/// </summary>
public enum DeliveryNotificationKind
{
    /// <summary>A delivery was created for a requisition.</summary>
    Created = 1,

    /// <summary>Preparation started for a delivery.</summary>
    PreparationStarted = 2,

    /// <summary>The delivery is ready to be dispatched.</summary>
    ReadyForDispatch = 3,

    /// <summary>The delivery was dispatched.</summary>
    Dispatched = 4,

    /// <summary>An unlinked delivery completed requisition fulfillment.</summary>
    RequisitionFulfilled = 5,

    /// <summary>The delivery was cancelled before dispatch.</summary>
    Cancelled = 6,

    /// <summary>Requisition fulfillment was recovered for a dispatched delivery.</summary>
    FulfillmentRecovered = 7
}

/// <summary>
/// Immutable facts a delivery notification needs. The Delivery module states
/// what happened; the API host decides who is authorized to be told, how the
/// notification reads, and which route it opens.
/// </summary>
public sealed record DeliveryNotification(
    DeliveryNotificationKind Kind,
    Guid DeliveryId,
    Guid RequisitionId,
    string DeliveryNumber,
    Guid ActorEmployeeId,
    string? Detail = null);

/// <summary>
/// Cross-module port implemented in the API host. Delivery never references
/// the Notifications module directly, and a notification failure can never
/// fail a delivery operation that has already committed.
/// </summary>
public interface IDeliveryNotificationSink
{
    Task NotifyAsync(
        DeliveryNotification notification,
        CancellationToken cancellationToken = default);
}
