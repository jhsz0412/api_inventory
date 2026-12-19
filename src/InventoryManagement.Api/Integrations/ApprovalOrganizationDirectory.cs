using Approvals.Application.Contracts;
using Organization.Application.DTOs.Departments;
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

        return department is null ? null : Map(department);
    }

    public async Task<IReadOnlyList<ApprovalDepartmentInfo>> GetDepartmentsAsync(
        CancellationToken cancellationToken = default) =>
        (await departmentService.GetAllAsync(cancellationToken)).Select(Map).ToArray();

    public async Task<IReadOnlyList<ApprovalEmployeeInfo>> GetActiveApproversAsync(
        Guid? departmentId,
        CancellationToken cancellationToken = default) =>
        (await employeeService.GetAllAsync(cancellationToken))
            .Where(employee => employee.IsActive &&
                (departmentId is null || employee.DepartmentId == departmentId))
            .Select(Map).ToArray();

    private static ApprovalDepartmentInfo Map(DepartmentResponse department) =>
        new(department.Id, department.Name, department.IsActive, department.IsProcessingDepartment, department.Code);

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
