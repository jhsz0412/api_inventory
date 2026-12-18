using Requisitions.Application.DTOs;

namespace Requisitions.Application.Contracts;

public interface IRequisitionOverviewQuery
{
    Task<RequisitionOverviewResponse> GetAsync(CancellationToken cancellationToken);
}
