namespace Requisitions.Application.DTOs;

/// <summary>
/// Warehouse issuance request. The backend supplies the issuance number, the
/// issuing employee, and the issuance timestamp; clients must not.
/// </summary>
public sealed class CreateRequisitionIssuanceRequest
{
    /// <summary>
    /// Client-generated idempotency identifier. Replaying the same request
    /// returns the original issuance document without deducting stock again.
    /// </summary>
    public Guid RequestId { get; init; }

    public string? Remarks { get; init; }

    public List<CreateRequisitionIssuanceItemRequest> Items { get; init; } = [];
}

public sealed class CreateRequisitionIssuanceItemRequest
{
    public Guid RequisitionItemId { get; init; }

    public Guid StorageLocationId { get; init; }

    public decimal QuantityIssued { get; init; }
}
