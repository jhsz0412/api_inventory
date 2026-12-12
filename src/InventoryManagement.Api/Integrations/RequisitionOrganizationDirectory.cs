using Organization.Application.Services.Departments;
using Organization.Application.Services.Employees;
using Requisitions.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the Organization application services to the read-only contract used
/// by the Requisitions module. Requisitions never accesses the Organization
/// DbContext directly.
/// </summary>
public sealed class RequisitionOrganizationDirectory(
    IEmployeeService employeeService,
    IDepartmentService departmentService) : IRequisitionOrganizationDirectory
{
    public async Task<IReadOnlyDictionary<Guid, RequisitionEmployeeInfo>>
        GetEmployeesAsync(
            IReadOnlyCollection<Guid> employeeIds,
            CancellationToken cancellationToken = default)
    {
        if (employeeIds.Count == 0)
            return new Dictionary<Guid, RequisitionEmployeeInfo>();

        var employees = await employeeService.GetByIdsAsync(
            employeeIds, cancellationToken);

        return employees.ToDictionary(
            employee => employee.Id,
            employee => new RequisitionEmployeeInfo(
                employee.Id,
                employee.EmployeeNumber,
                employee.FirstName,
                employee.MiddleName,
                employee.LastName,
                employee.DepartmentId,
                employee.IsActive));
    }

    public async Task<IReadOnlyDictionary<Guid, RequisitionDepartmentInfo>>
        GetDepartmentsAsync(
            IReadOnlyCollection<Guid> departmentIds,
            CancellationToken cancellationToken = default)
    {
        if (departmentIds.Count == 0)
            return new Dictionary<Guid, RequisitionDepartmentInfo>();

        var requestedIds = departmentIds.ToHashSet();

        var departments = await departmentService.GetAllAsync(
            cancellationToken);

        return departments
            .Where(department => requestedIds.Contains(department.Id))
            .ToDictionary(
                department => department.Id,
                department => new RequisitionDepartmentInfo(
                    department.Id,
                    department.Code,
                    department.Name,
                    department.IsActive));
    }
}
