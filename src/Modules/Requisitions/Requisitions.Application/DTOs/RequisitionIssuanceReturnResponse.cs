namespace Requisitions.Application.DTOs;

public sealed record RequisitionIssuanceReturnResponse(
    Guid Id,
    string ReferenceNumber,
    Guid RequisitionId,
    Guid IssuanceDocumentId,
    Guid ReturnedByEmployeeId,
    DateTime ReturnedAtUtc,
    string? Remarks,
    DateTime CreatedAtUtc,
    IReadOnlyCollection<RequisitionIssuanceReturnItemResponse> Items);

public sealed record RequisitionIssuanceReturnItemResponse(
    Guid Id,
    Guid IssuanceItemId,
    Guid StorageLocationId,
    decimal QuantityReturned);
