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

    /// <summary>
    /// Finds the issuance document created for a client request idempotency
    /// identifier. Used to replay a request without creating or deducting
    /// stock twice.
    /// </summary>
    Task<RequisitionIssuance?> GetByRequestIdAsync(
        Guid requisitionId,
        Guid requestId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Serializes warehouse issuance for one requisition. On SQL Server this
    /// takes a transaction-scoped application lock so concurrent requests
    /// cannot consume the same remaining quantity.
    /// </summary>
    Task AcquireIssuanceLockAsync(
        Guid requisitionId,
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
