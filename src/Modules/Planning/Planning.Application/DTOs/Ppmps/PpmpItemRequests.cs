namespace Planning.Application.DTOs.Ppmps;

public sealed record AddPpmpItemRequest(
    Guid InventoryItemId,
    decimal PlannedQuantity,
    decimal EstimatedUnitCost);

public sealed record UpdatePpmpItemRequest(
    decimal PlannedQuantity,
    decimal EstimatedUnitCost);
