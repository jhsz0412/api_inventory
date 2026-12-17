namespace Organization.Application.DTOs.Employees;

public sealed record EmployeeImportResult(
    int TotalRows,
    int Created,
    int Updated,
    int Unchanged,
    IReadOnlyList<EmployeeImportError> Errors);
