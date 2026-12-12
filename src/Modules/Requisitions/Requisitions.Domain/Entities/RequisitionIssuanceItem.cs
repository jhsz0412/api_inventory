namespace Requisitions.Domain.Entities;

/// <summary>
/// One stock line of a warehouse issuance document. The requisition item is
/// preserved so the issuance can always be traced back to the original RIS
/// requirement.
/// </summary>
public sealed class RequisitionIssuanceItem
{
    public Guid Id { get; private set; }

    public Guid IssuanceDocumentId { get; private set; }

    public Guid RequisitionItemId { get; private set; }

    public Guid InventoryItemId { get; private set; }

    public Guid StorageLocationId { get; private set; }

    public decimal QuantityIssued { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private RequisitionIssuanceItem()
    {
    }

    public RequisitionIssuanceItem(
        Guid issuanceDocumentId,
        Guid requisitionItemId,
        Guid inventoryItemId,
        Guid storageLocationId,
        decimal quantityIssued)
    {
        if (issuanceDocumentId == Guid.Empty)
            throw new ArgumentException(
                "Issuance document is required.",
                nameof(issuanceDocumentId));

        if (requisitionItemId == Guid.Empty)
            throw new ArgumentException(
                "Requisition item is required.",
                nameof(requisitionItemId));

        if (inventoryItemId == Guid.Empty)
            throw new ArgumentException(
                "Inventory item is required.",
                nameof(inventoryItemId));

        if (storageLocationId == Guid.Empty)
            throw new ArgumentException(
                "Storage location is required.",
                nameof(storageLocationId));

        if (quantityIssued <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(quantityIssued),
                "Issued quantity must be greater than zero.");

        Id = Guid.NewGuid();
        IssuanceDocumentId = issuanceDocumentId;
        RequisitionItemId = requisitionItemId;
        InventoryItemId = inventoryItemId;
        StorageLocationId = storageLocationId;
        QuantityIssued = quantityIssued;
        CreatedAtUtc = DateTime.UtcNow;
    }
}
