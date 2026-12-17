namespace Organization.Application.DTOs.Employees;

public sealed record EmployeeSpreadsheetRow(
    string EmployeeNumber,
    string FirstName,
    string? MiddleName,
    string LastName,
    string DepartmentCode,
    string? PositionCode,
    string? WorkEmail,
    string? ContactNumber,
    string Status);
