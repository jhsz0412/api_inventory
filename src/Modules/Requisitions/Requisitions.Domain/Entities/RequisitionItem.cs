namespace Requisitions.Domain.Entities;

public sealed class RequisitionItem
{
    public Guid Id { get; private set; }

    public Guid RequisitionId { get; private set; }

    public Guid PPMPItemId { get; private set; }

    public Guid InventoryItemId { get; private set; }

    public decimal QuantityRequested { get; private set; }

    public decimal FulfilledQuantity { get; private set; }

    /// <summary>
    /// Quantity that still has to be issued through warehouse issuance
    /// documents. It is derived from the requested and fulfilled quantities.
    /// </summary>
    public decimal RemainingQuantity => QuantityRequested - FulfilledQuantity;

    public bool IsFullyFulfilled => FulfilledQuantity >= QuantityRequested;

    /// <summary>
    /// Unit cost captured from the approved PPMP when the item was requested.
    /// Keeping the snapshot preserves historical budget utilization if the
    /// PPMP is later revised and reapproved.
    /// </summary>
    public decimal EstimatedUnitCost { get; private set; }

    public string? Notes { get; private set; }

    private RequisitionItem()
    {
    }

    public RequisitionItem(
        Guid requisitionId,
        Guid ppmpItemId,
        Guid inventoryItemId,
        decimal quantityRequested,
        decimal estimatedUnitCost,
        string? notes = null)
    {
        if (requisitionId == Guid.Empty)
            throw new ArgumentException(
                "Requisition is required.", nameof(requisitionId));

        if (ppmpItemId == Guid.Empty)
            throw new ArgumentException(
                "A PPMP item is required for every requisition item.",
                nameof(ppmpItemId));

        if (inventoryItemId == Guid.Empty)
            throw new ArgumentException(
                "Inventory item is required.", nameof(inventoryItemId));

        ValidateQuantity(quantityRequested);

        if (estimatedUnitCost < 0)
            throw new ArgumentOutOfRangeException(
                nameof(estimatedUnitCost),
                "Estimated unit cost cannot be negative.");

        if (notes?.Trim().Length > 500)
            throw new ArgumentException(
                "Item notes cannot exceed 500 characters.",
                nameof(notes));

        Id = Guid.NewGuid();
        RequisitionId = requisitionId;
        PPMPItemId = ppmpItemId;
        InventoryItemId = inventoryItemId;
        QuantityRequested = quantityRequested;
        EstimatedUnitCost = estimatedUnitCost;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    public void ChangeQuantity(decimal quantityRequested)
    {
        ValidateQuantity(quantityRequested);
        QuantityRequested = quantityRequested;
    }

    public void ChangeAmounts(
        decimal quantityRequested,
        decimal estimatedUnitCost)
    {
        ValidateQuantity(quantityRequested);

        if (estimatedUnitCost < 0)
            throw new ArgumentOutOfRangeException(
                nameof(estimatedUnitCost),
                "Estimated unit cost cannot be negative.");

        if (FulfilledQuantity > quantityRequested)
            throw new InvalidOperationException(
                "Requested quantity cannot be lower than the fulfilled quantity.");

        QuantityRequested = quantityRequested;
        EstimatedUnitCost = estimatedUnitCost;
    }

    public void UpdateNotes(string? notes)
    {
        if (notes?.Trim().Length > 500)
            throw new ArgumentException(
                "Item notes cannot exceed 500 characters.",
                nameof(notes));

        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    public void MarkFulfilled()
    {
        FulfilledQuantity = QuantityRequested;
    }

    /// <summary>
    /// Adds one warehouse issuance quantity to the cumulative fulfilled
    /// quantity. Partial issuances accumulate; the requested quantity is never
    /// exceeded.
    /// </summary>
    public void RecordIssuedQuantity(decimal quantityIssued)
    {
        if (quantityIssued <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(quantityIssued),
                "Issued quantity must be greater than zero.");

        if (FulfilledQuantity + quantityIssued > QuantityRequested)
            throw new InvalidOperationException(
                $"Issued quantity {quantityIssued} exceeds the remaining " +
                $"quantity {RemainingQuantity} for requisition item '{Id}'.");

        FulfilledQuantity += quantityIssued;
    }

    private static void ValidateQuantity(decimal quantityRequested)
    {
        if (quantityRequested <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(quantityRequested),
                "Requested quantity must be greater than zero.");
    }
}
