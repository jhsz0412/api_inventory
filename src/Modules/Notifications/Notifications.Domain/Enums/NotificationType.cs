namespace Notifications.Domain.Enums;

/// <summary>
/// Explicit notification types. Clients use these values to decide which copy
/// and route to show instead of parsing the message text.
/// </summary>
public enum NotificationType
{
    PpmpSubmitted = 1,
    PpmpReturned = 2,
    PpmpRejected = 3,
    PpmpStepCompleted = 4,
    PpmpFullyApproved = 5,
    PpmpCancelled = 6,
    RequisitionSubmitted = 7,
    RequisitionStepCompleted = 8,
    RequisitionFullyApproved = 9,
    RequisitionRejected = 10,
    ApprovalWorkflowNoValidApprover = 11,
    RequisitionReturned = 12,
    RequisitionCancelled = 13,
    RequisitionReadyForProcessing = 14,
    RequisitionApprovalWorkflowMissing = 15,
    FulfillmentPreparationStarted = 16,
    FulfillmentStockShortage = 17,
    FulfillmentCancelled = 18,
    RequisitionPartiallyIssued = 19,
    RequisitionFullyIssued = 20,
    RequisitionIssuanceReturned = 21,
    RequisitionIssuanceCorrected = 22,
    DeliveryCreated = 23,
    DeliveryPreparationStarted = 24,
    DeliveryReadyForDispatch = 25,
    DeliveryDispatched = 26,
    RequisitionFulfilledByDelivery = 27,
    DeliveryCancelled = 28,
    DeliveryFulfillmentRecovered = 29,
    InventoryLowStock = 30,
    InventoryOutOfStock = 31,
    InventoryStockTransferCompleted = 32,
    InventoryStockAdjustmentCompleted = 33,
    EmployeeDeactivated = 34,
    RolePermissionChanged = 35,
    ProcessingDepartmentConfigurationMissing = 36,
    PpmpApprovalWorkflowMissing = 37
}
