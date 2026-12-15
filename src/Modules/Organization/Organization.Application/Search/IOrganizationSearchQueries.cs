namespace Organization.Application.Search;

public sealed record EmployeeSearchResult(
    Guid Id,
    string EmployeeNumber,
    string FullName,
    Guid DepartmentId,
    string? DepartmentName,
    bool IsActive);

public sealed record DepartmentSearchResult(
    Guid Id,
    string Code,
    string Name,
    bool IsActive);

/// <summary>
/// Read-only employee search. Visibility follows the existing employee rule:
/// data.global.read shows every employee; otherwise only the caller's
/// department is visible.
/// </summary>
public interface IEmployeeSearchQuery
{
    Task<IReadOnlyList<EmployeeSearchResult>> SearchAsync(
        string query,
        Guid? departmentId,
        bool hasGlobalAccess,
        int limit,
        CancellationToken cancellationToken = default);
}

public interface IDepartmentSearchQuery
{
    Task<IReadOnlyList<DepartmentSearchResult>> SearchAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default);
}
