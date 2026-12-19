using Requisitions.Application.DTOs;

namespace Requisitions.Application.Contracts;

public interface IRequisitionTrackingQuery
{
    Task<RequisitionTrackingResponse> GetAsync(RequisitionTrackingRequest request, CancellationToken cancellationToken);
    Task<RequisitionTrackingDetailResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
}
