using Planning.Domain.Entities;

namespace Planning.Application.Contracts;

public sealed record PpmpFilter(
    Guid? FiscalYearId = null,
    Guid? DepartmentId = null,
    string? Status = null);

public interface IPpmpRepository
{
    Task<IReadOnlyList<Ppmp>> GetAllAsync(
        PpmpFilter filter,
        CancellationToken cancellationToken = default);

    Task<Ppmp?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Ppmp?> GetByIdInDepartmentAsync(
        Guid id,
        Guid departmentId,
        CancellationToken cancellationToken = default);

    Task<Ppmp?> GetByIdInDepartmentForUpdateAsync(
        Guid id,
        Guid departmentId,
        CancellationToken cancellationToken = default);

    Task<PpmpItem?> GetItemByIdAsync(
        Guid ppmpItemId,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsForDepartmentAsync(
        Guid fiscalYearId,
        Guid departmentId,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsByCodeAsync(
        Guid fiscalYearId,
        string code,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default);

    Task<bool> IsInventoryItemReferencedAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        Ppmp ppmp,
        CancellationToken cancellationToken = default);

    Task AddItemAsync(
        PpmpItem item,
        CancellationToken cancellationToken = default);

    Task AddHistoryAsync(
        PpmpApprovalHistory history,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
