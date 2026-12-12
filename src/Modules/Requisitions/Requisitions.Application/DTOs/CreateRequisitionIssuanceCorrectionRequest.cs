namespace Requisitions.Application.DTOs;

/// <summary>
/// Warehouse issuance correction request. The backend supplies the
/// correction number, the responsible employee, and the correction
/// timestamp; clients must not.
/// </summary>
public sealed class CreateRequisitionIssuanceCorrectionRequest
{
    /// <summary>
    /// Client-generated idempotency identifier. Replaying the same
    /// request returns the original correction document without
    /// adjusting stock again.
    /// </summary>
    public Guid RequestId { get; init; }

    public string? Remarks { get; init; }

    public List<CreateRequisitionIssuanceCorrectionItemRequest> Items { get; init; } = [];
}

public sealed class CreateRequisitionIssuanceCorrectionItemRequest
{
    public Guid IssuanceItemId { get; init; }

    public decimal CorrectedQuantity { get; init; }
}
