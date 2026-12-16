using Requisitions.Application.DTOs;

namespace Requisitions.Application.Interfaces;

public interface IRequisitionIssuanceService
{
    Task<RequisitionIssuanceDetailResponse> CreateAsync(
        Guid requisitionId,
        CreateRequisitionIssuanceRequest request,
        Guid issuedByEmployeeId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionIssuanceResponse>>
        GetByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default);

    Task<RequisitionIssuanceDetailResponse?> GetByIdAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Trusted cross-module read of an issuance document. It applies no
    /// departmental visibility; callers such as the fulfillment and delivery
    /// integrations enforce their own authorization. Never expose it over HTTP.
    /// </summary>
    Task<RequisitionIssuanceDetailResponse?> GetByIdForIntegrationAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default);

    Task<bool> HasIssuedDocumentAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);
}
