using Approvals.Application.Contracts;
using Organization.Application.DTOs.Employees;
using Organization.Application.Services.Departments;
using Organization.Application.Services.Employees;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the Organization application services to the read-only contract used
/// by the Approvals module. The Approvals module never accesses the
/// Organization DbContext directly.
/// </summary>
public sealed class ApprovalOrganizationDirectory(
    IEmployeeService employeeService,
    IDepartmentService departmentService) : IApprovalOrganizationDirectory
{
    public async Task<ApprovalEmployeeInfo?> GetEmployeeAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var employee = await employeeService.GetByIdAsync(
            employeeId, cancellationToken);

        return employee is null ? null : Map(employee);
    }

    public async Task<IReadOnlyDictionary<Guid, ApprovalEmployeeInfo>>
        GetEmployeesAsync(
            IReadOnlyCollection<Guid> employeeIds,
            CancellationToken cancellationToken = default)
    {
        var requestedIds = employeeIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        if (requestedIds.Length == 0)
            return new Dictionary<Guid, ApprovalEmployeeInfo>();

        var employees = await employeeService.GetByIdsAsync(
            requestedIds, cancellationToken);

        return employees.ToDictionary(
            employee => employee.Id,
            Map);
    }

    public async Task<ApprovalDepartmentInfo?> GetDepartmentAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        var department = await departmentService.GetByIdAsync(
            departmentId, cancellationToken);

        return department is null
            ? null
            : new ApprovalDepartmentInfo(
                department.Id,
                department.Name,
                department.IsActive);
    }

    private static ApprovalEmployeeInfo Map(EmployeeResponse employee)
    {
        return new ApprovalEmployeeInfo(
            employee.Id,
            employee.EmployeeNumber,
            employee.FirstName,
            employee.MiddleName,
            employee.LastName,
            employee.IsActive);
    }
}
