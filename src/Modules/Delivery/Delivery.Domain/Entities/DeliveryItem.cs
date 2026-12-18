
namespace Delivery.Domain.Entities;

public sealed class DeliveryItem
{
    public Guid Id { get; private set; }

    public Guid DeliveryId { get; private set; }

    public Guid InventoryItemId { get; private set; }

    public Guid StorageLocationId { get; private set; }

    public decimal QuantityPrepared { get; private set; }

    private DeliveryItem()
    {
    }

    public DeliveryItem(
        Guid inventoryItemId,
        Guid storageLocationId,
        decimal quantityPrepared)
    {
        if (inventoryItemId == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory item ID is required.",
                nameof(inventoryItemId));
        }

        if (storageLocationId == Guid.Empty)
        {
            throw new ArgumentException(
                "Storage location ID is required.",
                nameof(storageLocationId));
        }

        UpdateQuantity(quantityPrepared);

        Id = Guid.NewGuid();
        InventoryItemId = inventoryItemId;
        StorageLocationId = storageLocationId;
    }

    internal void UpdateQuantity(decimal quantityPrepared)
    {
        if (quantityPrepared <= 0 || quantityPrepared > 99999999999999.9999m ||
            decimal.Round(quantityPrepared, 4) != quantityPrepared)
        {
            throw new ArgumentOutOfRangeException(
                nameof(quantityPrepared),
                "Prepared quantity must be positive with at most 14 whole digits and four decimal places.");
        }

        QuantityPrepared = quantityPrepared;
    }

    internal void AssignToDelivery(Guid deliveryId)
    {
        if (deliveryId == Guid.Empty)
        {
            throw new ArgumentException(
                "Delivery ID is required.",
                nameof(deliveryId));
        }

        if (DeliveryId != Guid.Empty && DeliveryId != deliveryId)
        {
            throw new InvalidOperationException(
                "A delivery item cannot be moved to another delivery.");
        }

        DeliveryId = deliveryId;
    }
}
