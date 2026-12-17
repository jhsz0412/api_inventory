namespace Organization.Application.DTOs.Employees;

public sealed record EmployeeImportError(
    int RowNumber,
    string Column,
    string Message);
