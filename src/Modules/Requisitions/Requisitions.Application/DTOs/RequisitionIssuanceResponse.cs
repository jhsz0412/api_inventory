namespace Requisitions.Application.DTOs;

public sealed record RequisitionIssuanceResponse(
    Guid Id,
    string IssuanceNumber,
    Guid RequisitionId,
    Guid IssuedByEmployeeId,
    DateTime IssuedAtUtc,
    string Status,
    string? Remarks,
    DateTime CreatedAtUtc,
    IReadOnlyCollection<RequisitionIssuanceItemResponse> Items);

public sealed record RequisitionIssuanceItemResponse(
    Guid Id,
    Guid RequisitionItemId,
    Guid InventoryItemId,
    Guid StorageLocationId,
    decimal QuantityIssued);
