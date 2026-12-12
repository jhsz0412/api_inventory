using Requisitions.Application.DTOs;

namespace Requisitions.Application.Interfaces;

public interface IRequisitionIssuanceCorrectionService
{
    Task<RequisitionIssuanceCorrectionResponse> CreateAsync(
        Guid issuanceId,
        CreateRequisitionIssuanceCorrectionRequest request,
        Guid correctedByEmployeeId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionIssuanceCorrectionResponse>>
        GetByIssuanceIdAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default);

    Task<RequisitionIssuanceCorrectionResponse?> GetByIdAsync(
        Guid correctionId,
        CancellationToken cancellationToken = default);
}
