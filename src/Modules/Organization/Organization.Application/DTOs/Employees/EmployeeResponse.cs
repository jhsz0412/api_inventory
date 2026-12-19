namespace Organization.Application.DTOs.Employees;

public sealed record EmployeeResponse(
    Guid Id,
    string EmployeeNumber,
    string FirstName,
    string LastName,
    string? MiddleName,
    string? WorkEmail,
    string? ContactNumber,
    Guid DepartmentId,
    Guid? PositionId,
    bool IsActive,
    DateTime CreatedAtUtc,
    bool HasProfilePicture,
    DateTime? ProfilePictureUpdatedAtUtc,
    bool HasSignatureImage,
    DateTime? SignatureImageUpdatedAtUtc);
