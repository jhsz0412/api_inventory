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

    Task<bool> HasIssuedDocumentAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);
}
