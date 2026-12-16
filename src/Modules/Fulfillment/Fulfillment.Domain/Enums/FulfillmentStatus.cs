namespace Fulfillment.Domain.Enums;

/// <summary>
/// Lifecycle of a centralized fulfillment record. Issuance and delivery keep
/// their own separate statuses; this status tracks the fulfillment workflow
/// from acceptance through final receiving.
/// </summary>
public enum FulfillmentStatus
{
    Accepted = 1,
    Preparing = 2,
    PartiallyPrepared = 3,
    ReadyForRelease = 4,
    PartiallyReleased = 5,
    Released = 6,
    PartiallyReceived = 7,
    Completed = 8,
    OnHold = 9,
    Cancelled = 10
}
