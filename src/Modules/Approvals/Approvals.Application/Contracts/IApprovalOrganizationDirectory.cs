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

    Task<IReadOnlyDictionary<Guid, ApprovalEmployeeInfo>> GetEmployeesAsync(
        IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default);

    Task<ApprovalDepartmentInfo?> GetDepartmentAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ApprovalDepartmentInfo>> GetDepartmentsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ApprovalEmployeeInfo>> GetActiveApproversAsync(
        Guid? departmentId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Approver and actor identity as Approvals needs to display it. The display
/// name is composed here so every Approvals response renders the same format.
/// </summary>
public sealed record ApprovalEmployeeInfo(
    Guid EmployeeId,
    string EmployeeNumber,
    string FirstName,
    string? MiddleName,
    string LastName,
    bool IsActive)
{
    public string DisplayName =>
        string.Join(
            " ",
            new[] { FirstName, MiddleName, LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
}

public sealed record ApprovalDepartmentInfo(
    Guid DepartmentId,
    string Name,
    bool IsActive,
    bool IsProcessingDepartment = false,
    string? Code = null);
