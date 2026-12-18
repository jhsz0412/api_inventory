namespace Delivery.Application.DTOs;

public sealed class CreateDeliveryRequest : DeliveryPreparationRequest
{
    public Guid RequestId { get; init; }

    public Guid RequisitionId { get; init; }

    public Guid IssuanceId { get; init; }
}

public class DeliveryPreparationRequest
{
    public string? Remarks { get; init; }

    public DateOnly? PlannedDispatchDate { get; init; }

    public string? TransportMethod { get; init; }

    public string? VehicleDetails { get; init; }

    public string? TransportContact { get; init; }

    public string? DispatchRemarks { get; init; }

    public List<CreateDeliveryItemRequest> Items { get; init; } = [];
}

public sealed class CreateDeliveryItemRequest
{
    public Guid InventoryItemId { get; init; }

    public Guid StorageLocationId { get; init; }

    public decimal QuantityPrepared { get; init; }
}
