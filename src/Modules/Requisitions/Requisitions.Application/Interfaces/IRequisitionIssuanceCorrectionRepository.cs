using Requisitions.Domain.Entities;

namespace Requisitions.Application.Interfaces;

public interface IRequisitionIssuanceCorrectionRepository
{
    Task AddAsync(
        RequisitionIssuanceCorrection correction,
        CancellationToken cancellationToken = default);

    Task<RequisitionIssuanceCorrection?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the correction document created for a client request
    /// idempotency identifier. Used to replay a request without
    /// creating or adjusting stock again.
    /// </summary>
    Task<RequisitionIssuanceCorrection?> GetByRequestIdAsync(
        Guid requisitionId,
        Guid requestId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionIssuanceCorrection>> GetByIssuanceIdAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionIssuanceCorrectionItem>> GetItemsByIssuanceItemIdsAsync(
        IReadOnlyCollection<Guid> issuanceItemIds,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
