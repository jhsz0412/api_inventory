using Requisitions.Application.DTOs;

namespace Requisitions.Application.Contracts;

public interface IRequisitionHistoryQuery
{
    Task<RequisitionHistoryResponse> GetAsync(RequisitionHistoryRequest request, CancellationToken cancellationToken);
    Task<RequisitionHistoryDetailResponse?> GetByIdAsync(Guid id, RequisitionHistoryRequest request, CancellationToken cancellationToken);
}
