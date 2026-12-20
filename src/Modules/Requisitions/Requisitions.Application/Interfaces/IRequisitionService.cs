using Requisitions.Application.DTOs;

namespace Requisitions.Application.Interfaces;

public interface IRequisitionService
{
    Task<RequisitionResponse> CreateAsync(
        CreateRequisitionRequest request,
        Guid requestedByEmployeeId,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> ChangeReceivedByAsync(
        Guid requisitionId,
        UpdateRequisitionReceivedByRequest request,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a requisition without applying departmental visibility. This is
    /// reserved for trusted cross-module integrations, such as the approval
    /// workflow, whose own authorization rules decide access. It must never be
    /// called from a caller-facing HTTP endpoint; those must use
    /// <see cref="GetByIdAsync"/>.
    /// </summary>
    Task<RequisitionResponse?> GetByIdForIntegrationAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns true when the current caller may author the requisition.
    /// Authoring writes are limited to the caller's own department.
    /// Read visibility granted by data.global.read or by an approval
    /// assignment never qualifies.
    /// </summary>
    Task<bool> IsWritableByCurrentUserAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionResponse>> GetAllAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns every requisition without applying departmental visibility.
    /// Reserved for trusted cross-module integrations such as the centralized
    /// fulfillment queue. Never expose it over HTTP.
    /// </summary>
    Task<IReadOnlyCollection<RequisitionResponse>> GetAllForIntegrationAsync(
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> AddItemAsync(
        Guid requisitionId,
        AddRequisitionItemRequest request,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> AddItemsAsync(
        Guid requisitionId,
        AddRequisitionItemsRequest request,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> UpdateItemAsync(
        Guid requisitionId,
        Guid requisitionItemId,
        UpdateRequisitionItemRequest request,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> RemoveItemAsync(
        Guid requisitionId,
        Guid requisitionItemId,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> SubmitAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> ApproveAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> RejectAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> ReturnForRevisionAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> CancelAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);


    Task<RequisitionResponse?> FulfillAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<RequisitionResponse?> MarkFulfilledAfterDeliveryAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

}
