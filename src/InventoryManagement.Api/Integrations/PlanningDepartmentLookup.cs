using Organization.Application.Services.Departments;
using Planning.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Resolves departments for Planning through the Organization application
/// service. This keeps the Planning module independent of Organization's
/// persistence layer.
/// </summary>
public sealed class PlanningDepartmentLookup(
    IDepartmentService departmentService) : IPlanningDepartmentLookup
{
    public async Task<PlanningDepartmentInfo?> GetByIdAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        var department = await departmentService.GetByIdAsync(
            departmentId,
            cancellationToken);

        return department is null
            ? null
            : new PlanningDepartmentInfo(
                department.Id,
                department.Code,
                department.Name,
                department.IsActive);
    }
}
