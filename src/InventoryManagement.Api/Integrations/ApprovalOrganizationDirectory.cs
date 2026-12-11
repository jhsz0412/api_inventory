using Approvals.Application.Contracts;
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

        return employee is null
            ? null
            : new ApprovalEmployeeInfo(employee.Id, employee.IsActive);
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
}
