namespace Organization.Application.DTOs.Employees;

public sealed record EmployeeImportRow(
    int RowNumber,
    string? EmployeeNumber,
    string? FirstName,
    string? MiddleName,
    string? LastName,
    string? DepartmentCode,
    string? PositionCode,
    string? WorkEmail,
    string? ContactNumber,
    string? Status);
