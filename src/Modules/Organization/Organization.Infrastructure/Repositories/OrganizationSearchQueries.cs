using Microsoft.EntityFrameworkCore;
using Organization.Application.Search;
using Organization.Infrastructure.Persistence;

namespace Organization.Infrastructure.Repositories;

public sealed class EmployeeSearchQuery(
    OrganizationDbContext context) : IEmployeeSearchQuery
{
    public async Task<IReadOnlyList<EmployeeSearchResult>> SearchAsync(
        string query,
        Guid? departmentId,
        bool hasGlobalAccess,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var term = (query ?? string.Empty).Trim().ToLowerInvariant();

        if (term.Length == 0 || limit <= 0)
        {
            return [];
        }

        var joined =
            from employee in context.Employees.AsNoTracking()
            join department in context.Departments.AsNoTracking()
                on employee.DepartmentId equals department.Id
            select new
            {
                Employee = employee,
                DepartmentName = department.Name
            };

        if (!hasGlobalAccess)
        {
            if (departmentId is not Guid scopedDepartmentId)
            {
                return [];
            }

            joined = joined.Where(x => x.Employee.DepartmentId == scopedDepartmentId);
        }

        var rows = await joined
            .Where(x => x.Employee.EmployeeNumber.ToLower().Contains(term)
                        || x.Employee.FirstName.ToLower().Contains(term)
                        || x.Employee.LastName.ToLower().Contains(term)
                        || (x.Employee.MiddleName != null
                            && x.Employee.MiddleName.ToLower().Contains(term))
                        || (x.Employee.WorkEmail != null
                            && x.Employee.WorkEmail.ToLower().Contains(term))
                        || x.DepartmentName.ToLower().Contains(term))
            .OrderBy(x => x.Employee.LastName)
            .ThenBy(x => x.Employee.FirstName)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new EmployeeSearchResult(
                row.Employee.Id,
                row.Employee.EmployeeNumber,
                BuildFullName(
                    row.Employee.FirstName,
                    row.Employee.MiddleName,
                    row.Employee.LastName),
                row.Employee.DepartmentId,
                row.DepartmentName,
                row.Employee.IsActive))
            .ToList();
    }

    private static string BuildFullName(
        string firstName,
        string? middleName,
        string lastName)
    {
        return string.IsNullOrWhiteSpace(middleName)
            ? $"{firstName} {lastName}".Trim()
            : $"{firstName} {middleName} {lastName}".Trim();
    }
}

public sealed class DepartmentSearchQuery(
    OrganizationDbContext context) : IDepartmentSearchQuery
{
    public async Task<IReadOnlyList<DepartmentSearchResult>> SearchAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var term = (query ?? string.Empty).Trim().ToLowerInvariant();

        if (term.Length == 0 || limit <= 0)
        {
            return [];
        }

        var rows = await context.Departments
            .AsNoTracking()
            .Where(department => department.Code.ToLower().Contains(term)
                                 || department.Name.ToLower().Contains(term))
            .OrderBy(department => department.Name)
            .Take(limit)
            .Select(department => new DepartmentSearchResult(
                department.Id,
                department.Code,
                department.Name,
                department.IsActive))
            .ToListAsync(cancellationToken);

        return rows;
    }
}
