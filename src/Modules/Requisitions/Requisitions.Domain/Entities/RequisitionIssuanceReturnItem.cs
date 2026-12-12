namespace Requisitions.Domain.Entities;

/// <summary>
/// One stock line of a warehouse return document. It links the returned
/// quantity to the original issuance line and to the storage location
/// that receives the returned stock.
/// </summary>
public sealed class RequisitionIssuanceReturnItem
{
    public Guid Id { get; private set; }

    public Guid ReturnDocumentId { get; private set; }

    public Guid IssuanceItemId { get; private set; }

    public Guid StorageLocationId { get; private set; }

    public decimal QuantityReturned { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private RequisitionIssuanceReturnItem()
    {
    }

    public RequisitionIssuanceReturnItem(
        Guid returnDocumentId,
        Guid issuanceItemId,
        Guid storageLocationId,
        decimal quantityReturned)
    {
        if (returnDocumentId == Guid.Empty)
        {
            throw new ArgumentException(
                "Return document is required.",
                nameof(returnDocumentId));
        }

        if (issuanceItemId == Guid.Empty)
        {
            throw new ArgumentException(
                "Issuance item is required.",
                nameof(issuanceItemId));
        }

        if (storageLocationId == Guid.Empty)
        {
            throw new ArgumentException(
                "Storage location is required.",
                nameof(storageLocationId));
        }

        if (quantityReturned <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(quantityReturned),
                "Returned quantity must be greater than zero.");
        }

        Id = Guid.NewGuid();
        ReturnDocumentId = returnDocumentId;
        IssuanceItemId = issuanceItemId;
        StorageLocationId = storageLocationId;
        QuantityReturned = quantityReturned;
        CreatedAtUtc = DateTime.UtcNow;
    }
}
