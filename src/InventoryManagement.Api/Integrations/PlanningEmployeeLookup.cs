using Organization.Application.Services.Employees;
using Planning.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Supplies employee identity to Planning through the Organization application
/// service. Planning never accesses the Organization DbContext directly.
/// </summary>
public sealed class PlanningEmployeeLookup(
    IEmployeeService employeeService) : IPlanningEmployeeLookup
{
    public async Task<IReadOnlyDictionary<Guid, PlanningEmployeeInfo>>
        GetByIdsAsync(
            IReadOnlyCollection<Guid> employeeIds,
            CancellationToken cancellationToken = default)
    {
        var requestedIds = employeeIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        if (requestedIds.Length == 0)
            return new Dictionary<Guid, PlanningEmployeeInfo>();

        var employees = await employeeService.GetByIdsAsync(
            requestedIds, cancellationToken);

        return employees.ToDictionary(
            employee => employee.Id,
            employee => new PlanningEmployeeInfo(
                employee.Id,
                employee.EmployeeNumber,
                employee.FirstName,
                employee.MiddleName,
                employee.LastName,
                employee.IsActive));
    }
}
