namespace Fulfillment.Domain.Entities;

/// <summary>
/// Tracks one requisition item through preparation, issuance, and receiving.
/// The approved quantity is an immutable snapshot; the other quantities only
/// accumulate and never overwrite it.
/// </summary>
public sealed class FulfillmentItem
{
    public Guid Id { get; private set; }

    public Guid FulfillmentRecordId { get; private set; }

    public Guid RequisitionItemId { get; private set; }

    public Guid InventoryItemId { get; private set; }

    public decimal ApprovedQuantity { get; private set; }

    public decimal PreparedQuantity { get; private set; }

    public decimal IssuedQuantity { get; private set; }

    public decimal ReceivedQuantity { get; private set; }

    public Guid? WarehouseId { get; private set; }

    public Guid? StorageLocationId { get; private set; }

    public decimal OutstandingQuantity => ApprovedQuantity - IssuedQuantity;

    public decimal RemainingToPrepareQuantity => ApprovedQuantity - PreparedQuantity;

    public decimal PreparedNotIssuedQuantity => PreparedQuantity - IssuedQuantity;

    public decimal OutstandingToReceiveQuantity => IssuedQuantity - ReceivedQuantity;

    private FulfillmentItem()
    {
    }

    public FulfillmentItem(
        Guid fulfillmentRecordId,
        Guid requisitionItemId,
        Guid inventoryItemId,
        decimal approvedQuantity)
    {
        if (fulfillmentRecordId == Guid.Empty)
            throw new ArgumentException(
                "Fulfillment record is required.",
                nameof(fulfillmentRecordId));

        if (requisitionItemId == Guid.Empty)
            throw new ArgumentException(
                "Requisition item is required.",
                nameof(requisitionItemId));

        if (inventoryItemId == Guid.Empty)
            throw new ArgumentException(
                "Inventory item is required.",
                nameof(inventoryItemId));

        if (approvedQuantity <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(approvedQuantity),
                "Approved quantity must be greater than zero.");

        Id = Guid.NewGuid();
        FulfillmentRecordId = fulfillmentRecordId;
        RequisitionItemId = requisitionItemId;
        InventoryItemId = inventoryItemId;
        ApprovedQuantity = approvedQuantity;
    }

    /// <summary>
    /// Adds prepared quantity for the selected warehouse and storage location.
    /// Preparation never deducts inventory stock.
    /// </summary>
    public void PrepareQuantity(
        decimal quantity,
        Guid warehouseId,
        Guid storageLocationId)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(quantity),
                "Prepared quantity must be greater than zero.");

        if (warehouseId == Guid.Empty)
            throw new ArgumentException(
                "Warehouse is required.",
                nameof(warehouseId));

        if (storageLocationId == Guid.Empty)
            throw new ArgumentException(
                "Storage location is required.",
                nameof(storageLocationId));

        if (PreparedQuantity + quantity > ApprovedQuantity)
            throw new InvalidOperationException(
                $"Prepared quantity {PreparedQuantity + quantity} cannot exceed " +
                $"the approved quantity {ApprovedQuantity}.");

        if (StorageLocationId.HasValue &&
            StorageLocationId.Value != storageLocationId &&
            PreparedNotIssuedQuantity > 0)
        {
            throw new InvalidOperationException(
                "Prepared quantities that are not yet issued must be released " +
                "before changing the storage location.");
        }

        PreparedQuantity += quantity;
        WarehouseId = warehouseId;
        StorageLocationId = storageLocationId;
    }

    public void RecordIssuedQuantity(decimal quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(quantity),
                "Issued quantity must be greater than zero.");

        if (IssuedQuantity + quantity > PreparedQuantity)
            throw new InvalidOperationException(
                $"Issued quantity {IssuedQuantity + quantity} cannot exceed " +
                $"the prepared quantity {PreparedQuantity}.");

        if (IssuedQuantity + quantity > ApprovedQuantity)
            throw new InvalidOperationException(
                $"Issued quantity {IssuedQuantity + quantity} cannot exceed " +
                $"the approved quantity {ApprovedQuantity}.");

        IssuedQuantity += quantity;
    }

    public void RecordReceivedQuantity(decimal quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(quantity),
                "Received quantity must be greater than zero.");

        if (ReceivedQuantity + quantity > IssuedQuantity)
            throw new InvalidOperationException(
                $"Received quantity {ReceivedQuantity + quantity} cannot " +
                $"exceed the issued quantity {IssuedQuantity}.");

        ReceivedQuantity += quantity;
    }
}
