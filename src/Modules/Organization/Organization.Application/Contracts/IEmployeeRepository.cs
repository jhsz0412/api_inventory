
using Organization.Domain.Entities;

namespace Organization.Application.Contracts;

public interface IEmployeeRepository
{
    Task<IReadOnlyList<Employee>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Employee>> GetByDepartmentAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default);

    Task<Employee?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Employee?> GetByIdInDepartmentAsync(
        Guid id,
        Guid departmentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Employee>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default);

    Task<Employee?> GetByEmployeeNumberAsync(
        string employeeNumber,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns tracked employees for the given employee numbers so a batch
    /// import can update existing records in one save.
    /// </summary>
    Task<IReadOnlyList<Employee>> GetByEmployeeNumbersAsync(
        IReadOnlyCollection<string> employeeNumbers,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsByEmployeeNumberAsync(
        string employeeNumber,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        Employee employee,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
