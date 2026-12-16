using Requisitions.Application.Contracts;

namespace InventoryManagement.UnitTests.Requisitions;

/// <summary>
/// Test double for the designated centralized processing department. A null
/// department ID simulates "no processing department configured", which must
/// deny centralized warehouse actions.
/// </summary>
internal sealed class FakeProcessingDepartmentDirectory(Guid? departmentId)
    : IProcessingDepartmentDirectory
{
    public Guid? DepartmentId { get; set; } = departmentId;

    public Task<Guid?> GetProcessingDepartmentIdAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(DepartmentId);
    }
}
