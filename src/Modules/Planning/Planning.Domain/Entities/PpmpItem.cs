namespace Planning.Domain.Entities;

public sealed class PpmpItem
{
    public Guid Id { get; private set; }

    public Guid PpmpId { get; private set; }

    public Guid InventoryItemId { get; private set; }

    public decimal PlannedQuantity { get; private set; }

    public decimal EstimatedUnitCost { get; private set; }

    public decimal EstimatedTotalCost { get; private set; }

    /// <summary>
    /// Quantity captured when the PPMP was approved. This is the
    /// authorization baseline used by requisitions and utilization.
    /// </summary>
    public decimal? ApprovedQuantity { get; private set; }

    public decimal? ApprovedUnitCost { get; private set; }

    public decimal? ApprovedTotalCost { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    private PpmpItem()
    {
    }

    public PpmpItem(
        Guid ppmpId,
        Guid inventoryItemId,
        decimal plannedQuantity,
        decimal estimatedUnitCost)
    {
        if (ppmpId == Guid.Empty)
            throw new ArgumentException(
                "PPMP is required.", nameof(ppmpId));

        if (inventoryItemId == Guid.Empty)
            throw new ArgumentException(
                "Inventory item is required.", nameof(inventoryItemId));

        ValidateAmounts(plannedQuantity, estimatedUnitCost);

        Id = Guid.NewGuid();
        PpmpId = ppmpId;
        InventoryItemId = inventoryItemId;
        PlannedQuantity = plannedQuantity;
        EstimatedUnitCost = estimatedUnitCost;
        EstimatedTotalCost = CalculateTotalCost(plannedQuantity, estimatedUnitCost);
        CreatedAtUtc = DateTime.UtcNow;
        UpdatedAtUtc = CreatedAtUtc;
    }

    public void UpdateAmounts(
        decimal plannedQuantity,
        decimal estimatedUnitCost)
    {
        ValidateAmounts(plannedQuantity, estimatedUnitCost);

        PlannedQuantity = plannedQuantity;
        EstimatedUnitCost = estimatedUnitCost;
        EstimatedTotalCost = CalculateTotalCost(plannedQuantity, estimatedUnitCost);
        UpdatedAtUtc = DateTime.UtcNow;
    }

    internal void CaptureApprovedBaseline()
    {
        ApprovedQuantity = PlannedQuantity;
        ApprovedUnitCost = EstimatedUnitCost;
        ApprovedTotalCost = EstimatedTotalCost;
    }

    private static decimal CalculateTotalCost(
        decimal plannedQuantity,
        decimal estimatedUnitCost)
    {
        return decimal.Round(
            plannedQuantity * estimatedUnitCost,
            4,
            MidpointRounding.AwayFromZero);
    }

    private static void ValidateAmounts(
        decimal plannedQuantity,
        decimal estimatedUnitCost)
    {
        if (plannedQuantity <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(plannedQuantity),
                "Planned quantity must be greater than zero.");

        if (estimatedUnitCost < 0)
            throw new ArgumentOutOfRangeException(
                nameof(estimatedUnitCost),
                "Estimated unit cost cannot be negative.");
    }
}
