namespace Approvals.Application.Contracts;

/// <summary>
/// Read-only view of the Organization module that the Approvals module needs.
/// Implemented in the API host so Approvals never reaches into another
/// module's DbContext or database tables.
/// </summary>
public interface IApprovalOrganizationDirectory
{
    Task<ApprovalEmployeeInfo?> GetEmployeeAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<ApprovalDepartmentInfo?> GetDepartmentAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default);
}

public sealed record ApprovalEmployeeInfo(
    Guid EmployeeId,
    bool IsActive);

public sealed record ApprovalDepartmentInfo(
    Guid DepartmentId,
    string Name,
    bool IsActive);
