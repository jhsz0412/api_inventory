using Requisitions.Application.DTOs;

namespace Requisitions.Application.Contracts;

public interface IRequisitionListQuery
{
    Task<RequisitionListResponse> GetAsync(RequisitionListRequest request, CancellationToken cancellationToken);
}
