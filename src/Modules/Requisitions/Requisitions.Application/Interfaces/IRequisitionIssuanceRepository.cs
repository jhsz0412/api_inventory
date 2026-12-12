using Requisitions.Domain.Entities;

namespace Requisitions.Application.Interfaces;

public interface IRequisitionIssuanceRepository
{
    Task AddAsync(
        RequisitionIssuance issuance,
        CancellationToken cancellationToken = default);

    Task<RequisitionIssuance?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionIssuance>> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<bool> HasIssuedDocumentAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<int> GetNextMonthlySequenceAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default);
}
