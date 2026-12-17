
using Microsoft.EntityFrameworkCore;
using Organization.Application.Contracts;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace Organization.Infrastructure.Repositories;

public sealed class EmployeeRepository(
    OrganizationDbContext dbContext) : IEmployeeRepository
{
    public async Task<IReadOnlyList<Employee>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Employees
            .AsNoTracking()
            .OrderBy(employee => employee.EmployeeNumber)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Employee>> GetByDepartmentAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Employees
            .AsNoTracking()
            .Where(employee => employee.DepartmentId == departmentId)
            .OrderBy(employee => employee.EmployeeNumber)
            .ToListAsync(cancellationToken);
    }

    public async Task<Employee?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Employees
            .FirstOrDefaultAsync(
                employee => employee.Id == id,
                cancellationToken);
    }

    public async Task<Employee?> GetByIdInDepartmentAsync(
        Guid id,
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(
                employee =>
                    employee.Id == id &&
                    employee.DepartmentId == departmentId,
                cancellationToken);
    }

    public async Task<IReadOnlyList<Employee>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
            return [];

        var distinctIds = ids.Distinct().ToArray();

        return await dbContext.Employees
            .AsNoTracking()
            .Where(employee => distinctIds.Contains(employee.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<Employee?> GetByEmployeeNumberAsync(
        string employeeNumber,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Employees
            .FirstOrDefaultAsync(
                employee => employee.EmployeeNumber == employeeNumber,
                cancellationToken);
    }

    public async Task<bool> ExistsByEmployeeNumberAsync(
        string employeeNumber,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Employees.AnyAsync(
            employee => employee.EmployeeNumber == employeeNumber,
            cancellationToken);
    }

    public async Task<IReadOnlyList<Employee>> GetByEmployeeNumbersAsync(
        IReadOnlyCollection<string> employeeNumbers,
        CancellationToken cancellationToken = default)
    {
        var normalizedNumbers = employeeNumbers
            .Where(number => !string.IsNullOrWhiteSpace(number))
            .Select(number => number.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (normalizedNumbers.Length == 0)
            return [];

        return await dbContext.Employees
            .Where(employee => normalizedNumbers.Contains(employee.EmployeeNumber))
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(
        Employee employee,
        CancellationToken cancellationToken = default)
    {
        await dbContext.Employees.AddAsync(
            employee,
            cancellationToken);
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
