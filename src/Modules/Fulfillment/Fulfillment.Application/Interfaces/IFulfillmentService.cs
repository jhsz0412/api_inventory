using Fulfillment.Application.DTOs;

namespace Fulfillment.Application.Interfaces;

public interface IFulfillmentService
{
    Task<IReadOnlyCollection<FulfillmentQueueItemResponse>> GetQueueAsync(
        CancellationToken cancellationToken = default);

    Task<FulfillmentDashboardResponse> GetDashboardAsync(
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse?> GetByIdAsync(
        Guid fulfillmentId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse?> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse> AcceptAsync(
        Guid requisitionId,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse> PrepareAsync(
        Guid fulfillmentId,
        Guid requisitionItemId,
        PrepareFulfillmentItemRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse> AllocateAsync(
        Guid fulfillmentId,
        Guid requisitionItemId,
        AllocateFulfillmentItemRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse> CreatePackageAsync(
        Guid fulfillmentId,
        CreateFulfillmentPackageRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse> VerifyAsync(
        Guid fulfillmentId,
        VerifyFulfillmentRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse> IssueAsync(
        Guid fulfillmentId,
        IssueFulfillmentRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse> ReceiveAsync(
        Guid fulfillmentId,
        ReceiveFulfillmentRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse> PlaceOnHoldAsync(
        Guid fulfillmentId,
        HoldFulfillmentRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse> ResumeAsync(
        Guid fulfillmentId,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentDetailsResponse> CancelAsync(
        Guid fulfillmentId,
        HoldFulfillmentRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<FulfillmentEventResponse>> GetHistoryAsync(
        Guid fulfillmentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<FulfillmentWarehouseResponse>> GetWarehousesAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<FulfillmentStorageLocationResponse>>
        GetStorageLocationsAsync(
            Guid warehouseId,
            CancellationToken cancellationToken = default);

    Task<FulfillmentAvailabilityResponse> GetAvailabilityAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentPickingDocumentResponse> GetPickingDocumentAsync(
        Guid fulfillmentId,
        CancellationToken cancellationToken = default);

    Task<FulfillmentPackingDocumentResponse> GetPackingDocumentAsync(
        Guid fulfillmentId,
        CancellationToken cancellationToken = default);
}
