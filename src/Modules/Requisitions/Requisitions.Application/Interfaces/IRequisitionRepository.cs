using Requisitions.Application.DTOs;
using Requisitions.Domain.Entities;

namespace Requisitions.Application.Interfaces;

public interface IRequisitionRepository
{
    Task AddAsync(
        Requisition requisition,
        CancellationToken cancellationToken = default);

    Task<Requisition?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Requisition>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<bool> IsInventoryItemOnOpenRequisitionAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default);

    Task<bool> IsInventoryItemReferencedAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default);

    Task<int> GetNextMonthlySequenceAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionPpmpUsage>> GetPpmpItemUsageAsync(
        IReadOnlyCollection<Guid> ppmpItemIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs an operation inside a serializable transaction that holds a
    /// SQL Server application lock for each PPMP item. This serializes
    /// simultaneous requisition changes that consume the same allocation.
    /// </summary>
    Task<T> ExecuteWithPpmpAllocationLocksAsync<T>(
        IReadOnlyCollection<Guid> ppmpItemIds,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);

    Task AddItemAsync(
    RequisitionItem item,
        CancellationToken cancellationToken = default);
}
