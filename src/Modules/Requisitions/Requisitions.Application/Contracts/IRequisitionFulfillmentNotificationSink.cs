namespace Requisitions.Application.Contracts;

/// <summary>
/// Issuance document moments that are worth telling a person about. Individual
/// stock movements never raise a notification; only a completed business
/// document does.
/// </summary>
public enum RequisitionFulfillmentNotificationKind
{
    /// <summary>An issuance document was posted but the requisition is not complete.</summary>
    PartiallyIssued = 1,

    /// <summary>An issuance document completed the requisition.</summary>
    FullyIssued = 2,

    /// <summary>Stock was returned against an issuance document.</summary>
    IssuanceReturned = 3,

    /// <summary>An issuance document was corrected.</summary>
    IssuanceCorrected = 4,

    /// <summary>
    /// A new issuance document was posted through the fulfillment workflow. The
    /// dispatcher resolves whether it was partial or final from the committed
    /// requisition state.
    /// </summary>
    IssuancePosted = 5
}

/// <summary>
/// Immutable facts an issuance notification needs. The Requisitions module
/// states what happened; the API host resolves the requisition context and the
/// recipients, so the module stays free of notification concerns.
/// </summary>
public sealed record RequisitionFulfillmentNotification(
    RequisitionFulfillmentNotificationKind Kind,
    Guid RequisitionId,
    Guid DocumentId,
    string DocumentNumber,
    Guid ActorEmployeeId,
    bool IsFullyFulfilled = false,
    Guid? IssuedByEmployeeId = null,
    string? SourceDocumentNumber = null);

/// <summary>
/// Cross-module port implemented in the API host. A notification failure can
/// never fail an issuance, return or correction that has already committed.
/// </summary>
public interface IRequisitionFulfillmentNotificationSink
{
    Task NotifyAsync(
        RequisitionFulfillmentNotification notification,
        CancellationToken cancellationToken = default);
}
