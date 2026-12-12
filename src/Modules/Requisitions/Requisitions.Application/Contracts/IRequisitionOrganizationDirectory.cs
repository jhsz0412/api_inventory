namespace Requisitions.Application.Contracts;

/// <summary>
/// Read-only view of the Organization module that the Requisitions module
/// needs to build the RIS document. Implemented in the API host so the
/// Requisitions module never accesses another module's DbContext.
/// </summary>
public interface IRequisitionOrganizationDirectory
{
    Task<IReadOnlyDictionary<Guid, RequisitionEmployeeInfo>> GetEmployeesAsync(
        IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, RequisitionDepartmentInfo>> GetDepartmentsAsync(
        IReadOnlyCollection<Guid> departmentIds,
        CancellationToken cancellationToken = default);
}

public sealed record RequisitionEmployeeInfo(
    Guid EmployeeId,
    string EmployeeNumber,
    string FirstName,
    string? MiddleName,
    string LastName,
    Guid DepartmentId,
    bool IsActive)
{
    public string DisplayName =>
        string.Join(
            " ",
            new[] { FirstName, MiddleName, LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
}

public sealed record RequisitionDepartmentInfo(
    Guid DepartmentId,
    string Code,
    string Name,
    bool IsActive);
