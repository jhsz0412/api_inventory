namespace Requisitions.Application.DTOs;

public sealed record UpdateRequisitionItemRequest(
    decimal QuantityRequested,
    string? Notes);
