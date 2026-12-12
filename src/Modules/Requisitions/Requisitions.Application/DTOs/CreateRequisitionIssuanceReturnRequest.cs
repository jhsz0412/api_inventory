namespace Requisitions.Application.DTOs;

/// <summary>
/// Warehouse return request. The backend supplies the return number,
/// the responsible employee, and the return timestamp; clients must
/// not.
/// </summary>
public sealed class CreateRequisitionIssuanceReturnRequest
{
    /// <summary>
    /// Client-generated idempotency identifier. Replaying the same
    /// request returns the original return document without receiving
    /// stock again.
    /// </summary>
    public Guid RequestId { get; init; }

    public string? Remarks { get; init; }

    public List<CreateRequisitionIssuanceReturnItemRequest> Items { get; init; } = [];
}

public sealed class CreateRequisitionIssuanceReturnItemRequest
{
    public Guid IssuanceItemId { get; init; }

    public Guid StorageLocationId { get; init; }

    public decimal QuantityReturned { get; init; }
}
