namespace Organization.Application.DTOs.Employees;

/// <summary>
/// Optional filters applied to an employee export so the workbook can match
/// the rows currently visible in the employee table.
/// </summary>
public sealed record EmployeeExportFilter(
    string? Search = null,
    string? Status = null,
    Guid? DepartmentId = null);
