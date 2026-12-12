namespace Requisitions.Application.DTOs;

public sealed record RequisitionIssuanceCorrectionResponse(
    Guid Id,
    string ReferenceNumber,
    Guid RequisitionId,
    Guid IssuanceDocumentId,
    Guid CorrectedByEmployeeId,
    DateTime CorrectedAtUtc,
    string? Remarks,
    DateTime CreatedAtUtc,
    IReadOnlyCollection<RequisitionIssuanceCorrectionItemResponse> Items);

public sealed record RequisitionIssuanceCorrectionItemResponse(
    Guid Id,
    Guid IssuanceItemId,
    decimal OriginalQuantity,
    decimal CorrectedQuantity,
    decimal Difference);
