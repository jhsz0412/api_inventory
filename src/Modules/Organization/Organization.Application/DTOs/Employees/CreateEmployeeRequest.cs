namespace Organization.Application.DTOs.Employees;

public sealed record CreateEmployeeRequest(
    string EmployeeNumber,
    string FirstName,
    string LastName,
    Guid DepartmentId,
    Guid? PositionId,
    string? MiddleName,
    string? WorkEmail,
    string? ContactNumber,
    EmployeeImageUpload? ProfilePicture = null,
    EmployeeImageUpload? SignatureImage = null);
