namespace Fulfillment.Domain.Entities;

/// <summary>
/// One physical package prepared for a fulfillment record. Packages contain
/// captured item quantities and are immutable after creation.
/// </summary>
public sealed class FulfillmentPackage
{
    public Guid Id { get; private set; }

    public Guid FulfillmentRecordId { get; private set; }

    public Guid RequestId { get; private set; }

    public string PackageNumber { get; private set; } = string.Empty;

    public Guid PackedByEmployeeId { get; private set; }

    public DateTime PackedAtUtc { get; private set; }

    public string? Remarks { get; private set; }

    public IReadOnlyCollection<FulfillmentPackageItem> Items => _items.AsReadOnly();

    private readonly List<FulfillmentPackageItem> _items = [];

    private FulfillmentPackage()
    {
    }

    public FulfillmentPackage(
        Guid fulfillmentRecordId,
        Guid requestId,
        string packageNumber,
        Guid packedByEmployeeId,
        string? remarks)
    {
        if (fulfillmentRecordId == Guid.Empty)
            throw new ArgumentException(
                "Fulfillment record is required.",
                nameof(fulfillmentRecordId));

        if (requestId == Guid.Empty)
            throw new ArgumentException(
                "Request idempotency identifier is required.",
                nameof(requestId));

        if (string.IsNullOrWhiteSpace(packageNumber))
            throw new ArgumentException(
                "Package number is required.",
                nameof(packageNumber));

        if (packageNumber.Trim().Length > 40)
            throw new ArgumentException(
                "Package number cannot exceed 40 characters.",
                nameof(packageNumber));

        if (packedByEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "Packing employee is required.",
                nameof(packedByEmployeeId));

        if (remarks?.Trim().Length > 500)
            throw new ArgumentException(
                "Remarks cannot exceed 500 characters.",
                nameof(remarks));

        Id = Guid.NewGuid();
        FulfillmentRecordId = fulfillmentRecordId;
        RequestId = requestId;
        PackageNumber = packageNumber.Trim();
        PackedByEmployeeId = packedByEmployeeId;
        PackedAtUtc = DateTime.UtcNow;
        Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
    }

    public FulfillmentPackageItem AddItem(
        Guid requisitionItemId,
        Guid inventoryItemId,
        decimal quantityPacked)
    {
        if (_items.Any(item => item.RequisitionItemId == requisitionItemId))
            throw new InvalidOperationException(
                "A requisition item cannot appear more than once in a package.");

        var item = new FulfillmentPackageItem(
            Id,
            requisitionItemId,
            inventoryItemId,
            quantityPacked);

        _items.Add(item);
        return item;
    }
}

public sealed class FulfillmentPackageItem
{
    public Guid Id { get; private set; }

    public Guid FulfillmentPackageId { get; private set; }

    public Guid RequisitionItemId { get; private set; }

    public Guid InventoryItemId { get; private set; }

    public decimal QuantityPacked { get; private set; }

    private FulfillmentPackageItem()
    {
    }

    public FulfillmentPackageItem(
        Guid fulfillmentPackageId,
        Guid requisitionItemId,
        Guid inventoryItemId,
        decimal quantityPacked)
    {
        if (fulfillmentPackageId == Guid.Empty)
            throw new ArgumentException(
                "Package is required.",
                nameof(fulfillmentPackageId));

        if (requisitionItemId == Guid.Empty)
            throw new ArgumentException(
                "Requisition item is required.",
                nameof(requisitionItemId));

        if (inventoryItemId == Guid.Empty)
            throw new ArgumentException(
                "Inventory item is required.",
                nameof(inventoryItemId));

        if (quantityPacked <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(quantityPacked),
                "Packed quantity must be greater than zero.");

        Id = Guid.NewGuid();
        FulfillmentPackageId = fulfillmentPackageId;
        RequisitionItemId = requisitionItemId;
        InventoryItemId = inventoryItemId;
        QuantityPacked = quantityPacked;
    }
}
