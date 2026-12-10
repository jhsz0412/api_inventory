namespace Requisitions.Application.DTOs;

public sealed record AddRequisitionItemRequest(
    Guid PPMPItemId,
    Guid InventoryItemId,
    decimal QuantityRequested,
    string? Notes);
