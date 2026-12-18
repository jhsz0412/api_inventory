
using Delivery.Domain.Enums;

namespace Delivery.Application.DTOs;

public sealed class DeliveryResponse
{
    public Guid Id { get; init; }

    public string DeliveryNumber { get; init; } = string.Empty;

    public Guid RequisitionId { get; init; }

    public Guid? IssuanceId { get; init; }

    public string? RequisitionNumber { get; init; }

    public string? DepartmentName { get; init; }

    public string? IssuanceNumber { get; init; }

    public Guid? FulfillmentId { get; init; }

    public bool IsFulfillmentLinked => IssuanceId.HasValue;

    public DeliveryStatus Status { get; init; }

    public Guid? PreparedByEmployeeId { get; init; }

    public Guid? ReadyForDispatchByEmployeeId { get; init; }

    public Guid? DispatchedByEmployeeId { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? ReadyForDispatchAtUtc { get; init; }

    public DateTime? DispatchedAtUtc { get; init; }

    public string? Remarks { get; init; }

    public DateOnly? PlannedDispatchDate { get; init; }

    public string? TransportMethod { get; init; }

    public string? VehicleDetails { get; init; }

    public string? TransportContact { get; init; }

    public string? DispatchRemarks { get; init; }

    public DeliveryIssuanceAvailability? IssuanceAvailability { get; init; }

    public List<DeliveryItemResponse> Items { get; init; } = [];
}

public sealed class DeliveryItemResponse
{
    public Guid Id { get; init; }

    public Guid InventoryItemId { get; init; }

    public Guid StorageLocationId { get; init; }

    public decimal QuantityPrepared { get; init; }
}
