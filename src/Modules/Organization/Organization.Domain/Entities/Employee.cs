
namespace Organization.Domain.Entities;

public sealed class Employee
{
    public Guid Id { get; private set; }

    public string EmployeeNumber { get; private set; } = string.Empty;
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public string? MiddleName { get; private set; }
    public string? WorkEmail { get; private set; }
    public string? ContactNumber { get; private set; }

    public Guid DepartmentId { get; private set; }
    public Guid? PositionId { get; private set; }

    public byte[]? ProfilePictureData { get; private set; }
    public string? ProfilePictureContentType { get; private set; }
    public DateTime? ProfilePictureUpdatedAtUtc { get; private set; }

    public byte[]? SignatureImageData { get; private set; }
    public string? SignatureImageContentType { get; private set; }
    public DateTime? SignatureImageUpdatedAtUtc { get; private set; }

    public bool IsActive { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private Employee() { }

    public Employee(
        string employeeNumber,
        string firstName,
        string lastName,
        Guid departmentId,
        Guid? positionId = null,
        string? middleName = null,
        string? workEmail = null,
        string? contactNumber = null)
    {
        if (string.IsNullOrWhiteSpace(employeeNumber))
            throw new ArgumentException(
                "Employee number is required.", nameof(employeeNumber));

        if (string.IsNullOrWhiteSpace(firstName))
            throw new ArgumentException(
                "First name is required.", nameof(firstName));

        if (string.IsNullOrWhiteSpace(lastName))
            throw new ArgumentException(
                "Last name is required.", nameof(lastName));

        if (departmentId == Guid.Empty)
            throw new ArgumentException(
                "Department is required.", nameof(departmentId));

        Id = Guid.NewGuid();
        EmployeeNumber = employeeNumber.Trim();
        FirstName = firstName.Trim();
        LastName = lastName.Trim();
        MiddleName = NormalizeOptional(middleName);
        WorkEmail = NormalizeOptional(workEmail);
        ContactNumber = NormalizeOptional(contactNumber);

        DepartmentId = departmentId;
        PositionId = positionId;

        IsActive = true;
        CreatedAtUtc = DateTime.UtcNow;
    }

    public void UpdateDetails(
        string firstName,
        string lastName,
        Guid departmentId,
        Guid? positionId,
        string? middleName,
        string? workEmail,
        string? contactNumber)
    {
        if (string.IsNullOrWhiteSpace(firstName))
            throw new ArgumentException(
                "First name is required.", nameof(firstName));

        if (string.IsNullOrWhiteSpace(lastName))
            throw new ArgumentException(
                "Last name is required.", nameof(lastName));

        if (departmentId == Guid.Empty)
            throw new ArgumentException(
                "Department is required.", nameof(departmentId));

        FirstName = firstName.Trim();
        LastName = lastName.Trim();
        MiddleName = NormalizeOptional(middleName);
        WorkEmail = NormalizeOptional(workEmail);
        ContactNumber = NormalizeOptional(contactNumber);

        DepartmentId = departmentId;
        PositionId = positionId;
    }

    public void SetProfilePicture(byte[] data, string contentType)
    {
        ValidateImage(data, contentType);

        ProfilePictureData = data;
        ProfilePictureContentType = contentType;
        ProfilePictureUpdatedAtUtc = DateTime.UtcNow;
    }

    public void RemoveProfilePicture()
    {
        ProfilePictureData = null;
        ProfilePictureContentType = null;
        ProfilePictureUpdatedAtUtc = null;
    }

    public void SetSignatureImage(byte[] data, string contentType)
    {
        ValidateImage(data, contentType);

        SignatureImageData = data;
        SignatureImageContentType = contentType;
        SignatureImageUpdatedAtUtc = DateTime.UtcNow;
    }

    public void RemoveSignatureImage()
    {
        SignatureImageData = null;
        SignatureImageContentType = null;
        SignatureImageUpdatedAtUtc = null;
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void ValidateImage(byte[] data, string contentType)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (data.Length == 0)
            throw new ArgumentException(
                "Image data is required.", nameof(data));

        if (string.IsNullOrWhiteSpace(contentType))
            throw new ArgumentException(
                "Image content type is required.", nameof(contentType));
    }
}
