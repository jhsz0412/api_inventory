using Identity.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

public sealed class EmployeeAccountLookup(
    OrganizationDbContext organizationDbContext)
    : IEmployeeAccountLookup, IUserSpreadsheetEmployeeLookup
{
    public async Task<IReadOnlyDictionary<Guid, UserSpreadsheetEmployee>> GetByIdsAsync(
        IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken)
    {
        if (employeeIds.Count == 0)
            return new Dictionary<Guid, UserSpreadsheetEmployee>();

        return await organizationDbContext.Employees.AsNoTracking()
            .Where(employee => employeeIds.Contains(employee.Id))
            .Select(employee => new
            {
                employee.Id,
                Details = new UserSpreadsheetEmployee(employee.EmployeeNumber, employee.DepartmentId, employee.FirstName,
                    employee.MiddleName, employee.LastName)
            })
            .ToDictionaryAsync(employee => employee.Id, employee => employee.Details, cancellationToken);
    }

    public Task<bool> IsActiveEmployeeAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        return organizationDbContext.Employees
            .AnyAsync(
                employee => employee.Id == employeeId
                    && employee.IsActive,
                cancellationToken);
    }

    public Task<Guid?> GetActiveDepartmentIdAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        return organizationDbContext.Employees
            .Where(employee => employee.Id == employeeId
                && employee.IsActive)
            .Join(
                organizationDbContext.Departments.Where(
                    department => department.IsActive),
                employee => employee.DepartmentId,
                department => department.Id,
                (employee, department) => (Guid?)department.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
