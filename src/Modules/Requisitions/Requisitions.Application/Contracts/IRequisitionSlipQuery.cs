using Requisitions.Application.DTOs;

namespace Requisitions.Application.Contracts;

public interface IRequisitionSlipQuery
{
    Task<RequisitionSlip?> GetAsync(Guid requisitionId, CancellationToken cancellationToken);
}
