using Requisitions.Domain.Entities;

namespace Requisitions.Application.Interfaces;

public interface IRequisitionIssuanceReturnRepository
{
    Task AddAsync(
        RequisitionIssuanceReturn returnDocument,
        CancellationToken cancellationToken = default);

    Task<RequisitionIssuanceReturn?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the return document created for a client request
    /// idempotency identifier. Used to replay a request without
    /// creating or receiving stock again.
    /// </summary>
    Task<RequisitionIssuanceReturn?> GetByRequestIdAsync(
        Guid requisitionId,
        Guid requestId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionIssuanceReturn>> GetByIssuanceIdAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionIssuanceReturnItem>> GetItemsByIssuanceItemIdsAsync(
        IReadOnlyCollection<Guid> issuanceItemIds,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
