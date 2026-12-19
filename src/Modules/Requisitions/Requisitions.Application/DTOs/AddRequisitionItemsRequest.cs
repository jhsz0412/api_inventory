namespace Requisitions.Application.DTOs;

public sealed record AddRequisitionItemsRequest(
    IReadOnlyCollection<AddRequisitionItemRequest> Items);
