namespace Fulfillment.Domain.Entities;

/// <summary>
/// Immutable picking/preparation record for one item. The picking document is
/// generated from these saved records, never from client-supplied values.
/// </summary>
public sealed class FulfillmentPickingRecord
{
    public Guid Id { get; private set; }

    public Guid FulfillmentRecordId { get; private set; }

    public Guid RequisitionItemId { get; private set; }

    public Guid InventoryItemId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid StorageLocationId { get; private set; }

    public decimal QuantityPicked { get; private set; }

    public Guid PickedByEmployeeId { get; private set; }

    public string? Remarks { get; private set; }

    public DateTime PickedAtUtc { get; private set; }

    private FulfillmentPickingRecord()
    {
    }

    public FulfillmentPickingRecord(
        Guid fulfillmentRecordId,
        Guid requisitionItemId,
        Guid inventoryItemId,
        Guid warehouseId,
        Guid storageLocationId,
        decimal quantityPicked,
        Guid pickedByEmployeeId,
        string? remarks)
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

        if (warehouseId == Guid.Empty)
            throw new ArgumentException("Warehouse is required.", nameof(warehouseId));

        if (storageLocationId == Guid.Empty)
            throw new ArgumentException(
                "Storage location is required.",
                nameof(storageLocationId));

        if (quantityPicked <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(quantityPicked),
                "Picked quantity must be greater than zero.");

        if (pickedByEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "Picking employee is required.",
                nameof(pickedByEmployeeId));

        if (remarks?.Trim().Length > 500)
            throw new ArgumentException(
                "Remarks cannot exceed 500 characters.",
                nameof(remarks));

        Id = Guid.NewGuid();
        FulfillmentRecordId = fulfillmentRecordId;
        RequisitionItemId = requisitionItemId;
        InventoryItemId = inventoryItemId;
        WarehouseId = warehouseId;
        StorageLocationId = storageLocationId;
        QuantityPicked = quantityPicked;
        PickedByEmployeeId = pickedByEmployeeId;
        Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        PickedAtUtc = DateTime.UtcNow;
    }
}
