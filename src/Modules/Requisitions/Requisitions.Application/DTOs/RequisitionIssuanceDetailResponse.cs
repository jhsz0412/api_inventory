namespace Requisitions.Application.DTOs;

/// <summary>
/// Printable warehouse issuance document. It combines the issuance record with
/// the original RIS signatories and the issued inventory details.
/// </summary>
public sealed record RequisitionIssuanceDetailResponse(
    Guid Id,
    string IssuanceNumber,
    Guid RequisitionId,
    string RequisitionNumber,
    string? ResponsibilityCenterCode,
    RequisitionPartyResponse? RequestedBy,
    RequisitionPartyResponse? ApprovedBy,
    RequisitionPartyResponse? IssuedBy,
    RequisitionPartyResponse? ReceivedBy,
    DateTime IssuedAtUtc,
    string Status,
    string? Remarks,
    IReadOnlyCollection<RequisitionIssuanceDetailItemResponse> Items);

public sealed record RequisitionIssuanceDetailItemResponse(
    Guid Id,
    Guid RequisitionItemId,
    Guid InventoryItemId,
    string? StockNumber,
    string? ItemName,
    string? UnitOfMeasure,
    Guid StorageLocationId,
    string? StorageLocationCode,
    string? StorageLocationName,
    string? WarehouseCode,
    string? WarehouseName,
    decimal QuantityIssued);
