using Fulfillment.Application.Contracts;
using Requisitions.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

public sealed class FulfillmentOrganizationDirectory(
    IRequisitionOrganizationDirectory organizationDirectory)
    : IFulfillmentOrganizationDirectory
{
    public async Task<IReadOnlyDictionary<Guid, FulfillmentDepartmentInfo>>
        GetDepartmentsAsync(
            IReadOnlyCollection<Guid> departmentIds,
            CancellationToken cancellationToken = default)
    {
        var departments = await organizationDirectory.GetDepartmentsAsync(
            departmentIds,
            cancellationToken);

        return departments.ToDictionary(
            pair => pair.Key,
            pair => new FulfillmentDepartmentInfo(
                pair.Value.DepartmentId,
                pair.Value.Code,
                pair.Value.Name,
                pair.Value.IsActive));
    }

    public async Task<IReadOnlyDictionary<Guid, FulfillmentEmployeeInfo>>
        GetEmployeesAsync(
            IReadOnlyCollection<Guid> employeeIds,
            CancellationToken cancellationToken = default)
    {
        var employees = await organizationDirectory.GetEmployeesAsync(
            employeeIds,
            cancellationToken);

        return employees.ToDictionary(
            pair => pair.Key,
            pair => new FulfillmentEmployeeInfo(
                pair.Value.EmployeeId,
                pair.Value.EmployeeNumber,
                BuildFullName(pair.Value),
                pair.Value.DepartmentId,
                pair.Value.IsActive));
    }

    private static string BuildFullName(RequisitionEmployeeInfo employee)
    {
        var middle = string.IsNullOrWhiteSpace(employee.MiddleName)
            ? null
            : employee.MiddleName.Trim();

        return string.Join(
            " ",
            new[] { employee.FirstName, middle, employee.LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part))
                .Select(part => part!.Trim()));
    }
}
