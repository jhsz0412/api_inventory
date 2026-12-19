namespace Organization.Application.DTOs.Employees;

public sealed record EmployeeImageUpload(
    byte[] Content,
    string ContentType,
    string FileName);
