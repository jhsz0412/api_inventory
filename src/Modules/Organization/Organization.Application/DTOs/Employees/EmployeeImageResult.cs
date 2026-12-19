namespace Organization.Application.DTOs.Employees;

public sealed record EmployeeImageResult(
    byte[] Content,
    string ContentType,
    DateTime? UpdatedAtUtc);
