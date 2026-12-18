
using Delivery.Domain.Enums;

namespace Delivery.Domain.Entities;

public sealed class Delivery
{
    private readonly List<DeliveryItem> _items = [];

    public Guid Id { get; private set; }

    public string DeliveryNumber { get; private set; } = string.Empty;

    public Guid RequisitionId { get; private set; }

    /// <summary>
    /// When set, the delivery transfers stock that was already formally issued
    /// through this Requisitions issuance document. Dispatch then does not
    /// deduct stock a second time. Null for unrelated delivery workflows.
    /// </summary>
    public Guid? IssuanceId { get; private set; }

    public bool IsFulfillmentLinked => IssuanceId.HasValue;

    public Guid? ClientRequestId { get; private set; }

    public DeliveryStatus Status { get; private set; }

    public Guid? PreparedByEmployeeId { get; private set; }

    public Guid? ReadyForDispatchByEmployeeId { get; private set; }

    public Guid? DispatchedByEmployeeId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? ReadyForDispatchAtUtc { get; private set; }

    public DateTime? DispatchedAtUtc { get; private set; }

    public string? Remarks { get; private set; }

    public DateOnly? PlannedDispatchDate { get; private set; }

    public string? TransportMethod { get; private set; }

    public string? VehicleDetails { get; private set; }

    public string? TransportContact { get; private set; }

    public string? DispatchRemarks { get; private set; }

    public IReadOnlyCollection<DeliveryItem> Items => _items.AsReadOnly();

    private Delivery()
    {
    }

    public Delivery(
        string deliveryNumber,
        Guid requisitionId,
        Guid preparedByEmployeeId,
        string? remarks = null,
        Guid? clientRequestId = null)
    {
        if (string.IsNullOrWhiteSpace(deliveryNumber))
        {
            throw new ArgumentException(
                "Delivery number is required.",
                nameof(deliveryNumber));
        }

        if (deliveryNumber.Trim().Length > 50)
        {
            throw new ArgumentException(
                "Delivery number cannot exceed 50 characters.",
                nameof(deliveryNumber));
        }

        if (requisitionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Requisition ID is required.",
                nameof(requisitionId));
        }

        if (preparedByEmployeeId == Guid.Empty)
        {
            throw new ArgumentException(
                "Preparing employee ID is required.",
                nameof(preparedByEmployeeId));
        }

        Id = Guid.NewGuid();
        DeliveryNumber = deliveryNumber.Trim();
        RequisitionId = requisitionId;
        PreparedByEmployeeId = preparedByEmployeeId;
        ClientRequestId = clientRequestId;
        Status = DeliveryStatus.Preparing;
        CreatedAtUtc = DateTime.UtcNow;
        Remarks = NormalizeRemarks(remarks);
    }

    public void LinkToIssuance(Guid issuanceId)
    {
        if (issuanceId == Guid.Empty)
            throw new ArgumentException(
                "Issuance ID cannot be empty.",
                nameof(issuanceId));

        if (Status != DeliveryStatus.Preparing)
            throw new InvalidOperationException(
                "A delivery can only be linked to an issuance while it is being prepared.");

        if (IssuanceId.HasValue && IssuanceId.Value != issuanceId)
            throw new InvalidOperationException(
                "The delivery is already linked to a different issuance document.");

        IssuanceId = issuanceId;
    }

    public void AddItem(DeliveryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (Status != DeliveryStatus.Preparing)
        {
            throw new InvalidOperationException(
                "Items can only be added while the delivery is being prepared.");
        }

        if (_items.Any(x => x.InventoryItemId == item.InventoryItemId &&
            x.StorageLocationId == item.StorageLocationId))
        {
            throw new InvalidOperationException(
                "An inventory item and storage location can only appear once in a delivery.");
        }

        item.AssignToDelivery(Id);
        _items.Add(item);
    }

    public void UpdatePreparation(
        Guid employeeId,
        IReadOnlyCollection<DeliveryItem> items,
        string? remarks,
        DateOnly? plannedDispatchDate,
        string? transportMethod,
        string? vehicleDetails,
        string? transportContact,
        string? dispatchRemarks)
    {
        if (Status != DeliveryStatus.Preparing)
            throw new InvalidOperationException("Only a delivery being prepared can be edited.");

        if (employeeId == Guid.Empty || items.Count == 0)
            throw new ArgumentException("A preparing employee and at least one delivery item are required.");

        var itemKeys = items.ToDictionary(item => (item.InventoryItemId, item.StorageLocationId));
        var normalizedRemarks = NormalizeRemarks(remarks);
        var normalizedMethod = NormalizeText(transportMethod, 80, "Transport method");
        var normalizedVehicle = NormalizeText(vehicleDetails, 150, "Vehicle details");
        var normalizedContact = NormalizeText(transportContact, 150, "Transport contact");
        var normalizedDispatchRemarks = NormalizeText(dispatchRemarks, 500, "Dispatch remarks");

        _items.RemoveAll(item => !itemKeys.ContainsKey((item.InventoryItemId, item.StorageLocationId)));

        foreach (var item in _items)
        {
            var key = (item.InventoryItemId, item.StorageLocationId);
            item.UpdateQuantity(itemKeys[key].QuantityPrepared);
            itemKeys.Remove(key);
        }

        foreach (var item in itemKeys.Values)
            AddItem(item);

        PreparedByEmployeeId = employeeId;
        Remarks = normalizedRemarks;
        PlannedDispatchDate = plannedDispatchDate;
        TransportMethod = normalizedMethod;
        VehicleDetails = normalizedVehicle;
        TransportContact = normalizedContact;
        DispatchRemarks = normalizedDispatchRemarks;
    }

    public void MarkReadyForDispatch(Guid? employeeId = null)
    {
        if (Status != DeliveryStatus.Preparing)
        {
            throw new InvalidOperationException(
                "Only a delivery being prepared can be marked ready for dispatch.");
        }

        if (_items.Count == 0)
        {
            throw new InvalidOperationException(
                "A delivery must contain at least one item.");
        }

        ReadyForDispatchByEmployeeId = employeeId;
        ReadyForDispatchAtUtc = DateTime.UtcNow;
        Status = DeliveryStatus.ReadyForDispatch;
    }

    public void Dispatch(Guid dispatchedByEmployeeId)
    {
        if (Status != DeliveryStatus.ReadyForDispatch)
        {
            throw new InvalidOperationException(
                "Only a delivery ready for dispatch can be dispatched.");
        }

        if (dispatchedByEmployeeId == Guid.Empty)
        {
            throw new ArgumentException(
                "Dispatching employee ID is required.",
                nameof(dispatchedByEmployeeId));
        }

        DispatchedByEmployeeId = dispatchedByEmployeeId;
        DispatchedAtUtc = DateTime.UtcNow;
        Status = DeliveryStatus.Dispatched;
    }

    public void Cancel(string? remarks = null)
    {
        if (Status == DeliveryStatus.Dispatched)
        {
            throw new InvalidOperationException(
                "A dispatched delivery cannot be cancelled.");
        }

        if (Status == DeliveryStatus.Cancelled)
        {
            throw new InvalidOperationException(
                "The delivery is already cancelled.");
        }

        Status = DeliveryStatus.Cancelled;

        if (!string.IsNullOrWhiteSpace(remarks))
        {
            Remarks = NormalizeRemarks(remarks);
        }
    }

    private static string? NormalizeRemarks(string? remarks) =>
        NormalizeText(remarks, 500, "Remarks");

    private static string? NormalizeText(string? value, int maxLength, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = value.Trim();
        if (normalized.Length > maxLength)
            throw new ArgumentException($"{label} cannot exceed {maxLength} characters.");

        return normalized;
    }
}
