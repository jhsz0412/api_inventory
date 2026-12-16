using Requisitions.Application.Contracts;
using Organization.Application.Services.Departments;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the Organization department service to the processing department
/// contract used by Requisitions, Fulfillment, and Delivery. The designation
/// comes from Organization data; nothing is hardcoded.
/// </summary>
public sealed class ProcessingDepartmentDirectory(
    IDepartmentService departmentService)
    : Requisitions.Application.Contracts.IProcessingDepartmentDirectory,
      Fulfillment.Application.Contracts.IProcessingDepartmentDirectory,
      Delivery.Application.Contracts.IProcessingDepartmentDirectory
{
    public async Task<Guid?> GetProcessingDepartmentIdAsync(
        CancellationToken cancellationToken = default)
    {
        var department = await departmentService.GetProcessingDepartmentAsync(
            cancellationToken);

        return department is not null && department.IsActive
            ? department.Id
            : null;
    }
}
