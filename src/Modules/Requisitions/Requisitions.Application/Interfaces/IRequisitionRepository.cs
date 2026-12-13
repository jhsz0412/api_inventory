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

    /// <summary>
    /// Returns one requisition only when it belongs to the department.
    /// Read-only queries use this overload so another department's requisition
    /// is treated as not found.
    /// </summary>
    Task<Requisition?> GetByIdInDepartmentAsync(
        Guid id,
        Guid departmentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns one tracked requisition only when it belongs to the department.
    /// Mutations use this overload so a caller can never change another
    /// department's requisition.
    /// </summary>
    Task<Requisition?> GetByIdInDepartmentForUpdateAsync(
        Guid id,
        Guid departmentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Requisition>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Requisition>> GetAllInDepartmentAsync(
        Guid departmentId,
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
