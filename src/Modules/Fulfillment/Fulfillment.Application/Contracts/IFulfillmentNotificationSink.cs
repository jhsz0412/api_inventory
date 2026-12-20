namespace Fulfillment.Application.Contracts;

/// <summary>
/// Fulfillment moments that are worth telling a person about. Routine
/// allocation, packing and verification updates are deliberately excluded so
/// the feed stays signal, not noise.
/// </summary>
public enum FulfillmentNotificationKind
{
    /// <summary>The first preparation step was recorded for the requisition.</summary>
    PreparationStarted = 1,

    /// <summary>Allocated quantity cannot be covered by the selected location.</summary>
    StockShortage = 2,

    /// <summary>The fulfillment record was cancelled.</summary>
    Cancelled = 3,

    /// <summary>
    /// An issuance document was posted inside the fulfillment workflow. Raised
    /// by the fulfillment owner only after the shared transaction commits.
    /// </summary>
    IssuancePosted = 4
}

/// <summary>
/// Immutable facts a fulfillment notification needs. The Fulfillment module
/// states what happened; the API host decides who is told, how it reads, and
/// which route it opens.
/// </summary>
public sealed record FulfillmentNotification(
    FulfillmentNotificationKind Kind,
    Guid FulfillmentId,
    Guid RequisitionId,
    string RequisitionNumber,
    Guid RequestingDepartmentId,
    Guid ProcessingDepartmentId,
    Guid RequestedByEmployeeId,
    Guid ActorEmployeeId,
    Guid? RequisitionItemId = null,
    string? Detail = null,
    Guid? IssuanceId = null,
    string? IssuanceNumber = null);

/// <summary>
/// Cross-module port implemented in the API host. Fulfillment never references
/// the Notifications module directly, and a notification failure can never fail
/// a fulfillment operation that has already been saved.
/// </summary>
public interface IFulfillmentNotificationSink
{
    Task NotifyAsync(
        FulfillmentNotification notification,
        CancellationToken cancellationToken = default);
}
