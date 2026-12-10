namespace Identity.Domain.Entities;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid EmployeeId { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? UpdatedUtc { get; set; }

    public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();

    public void ChangePassword(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException(
                "Password hash is required.", nameof(passwordHash));

        PasswordHash = passwordHash;
        InvalidateSessions();
    }

    public void SetActive(bool isActive)
    {
        if (IsActive == isActive)
            return;

        IsActive = isActive;
        InvalidateSessions();
    }

    public void ChangeEmployee(Guid employeeId)
    {
        if (employeeId == Guid.Empty)
            throw new ArgumentException(
                "A valid employee is required.", nameof(employeeId));

        if (EmployeeId == employeeId)
            return;

        EmployeeId = employeeId;
        InvalidateSessions();
    }

    public void InvalidateSessions()
    {
        SecurityStamp = Guid.NewGuid().ToString("N");
        UpdatedUtc = DateTimeOffset.UtcNow;
    }
}