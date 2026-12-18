namespace Fulfillment.Domain.Enums;

public enum FulfillmentEventType
{
    FulfillmentCreated = 1,
    FulfillmentAccepted = 2,
    PreparationStarted = 3,
    ItemPrepared = 4,
    PreparationQuantityUpdated = 5,
    StockShortageIdentified = 6,
    FulfillmentPlacedOnHold = 7,
    FulfillmentResumed = 8,
    ItemsVerified = 9,
    InventoryIssued = 10,
    DeliveryCreated = 11,
    DeliveryUpdated = 12,
    ItemsReceived = 13,
    ReceivingDiscrepancyReported = 14,
    FulfillmentCompleted = 15,
    FulfillmentCancelled = 16,
    ItemAllocated = 17,
    ItemPicked = 18,
    PackageCreated = 19,
    ItemPacked = 20,
    VerificationInvalidated = 21,
    ReceivingDiscrepancyUnderReview = 22,
    ReceivingDiscrepancyResolved = 23,
    DeliveryReturnRecorded = 24
}
