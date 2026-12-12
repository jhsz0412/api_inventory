using Requisitions.Application.DTOs;

namespace Requisitions.Application.Interfaces;

public interface IRequisitionIssuanceReturnService
{
    Task<RequisitionIssuanceReturnResponse> CreateAsync(
        Guid issuanceId,
        CreateRequisitionIssuanceReturnRequest request,
        Guid returnedByEmployeeId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionIssuanceReturnResponse>>
        GetByIssuanceIdAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default);

    Task<RequisitionIssuanceReturnResponse?> GetByIdAsync(
        Guid returnId,
        CancellationToken cancellationToken = default);
}
