
namespace Organization.Domain.Entities;

public sealed class Department : IOrganizationDirectoryEntry
{
    public Guid Id { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    /// <summary>
    /// True when this department is the single centralized processing
    /// department that handles requisition fulfillment. The database enforces
    /// at most one true value with a filtered unique index.
    /// </summary>
    public bool IsProcessingDepartment { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private Department()
    {
        // Required by EF Core.
    }

    public Department(string code, string name)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Department code is required.", nameof(code));

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Department name is required.", nameof(name));

        Id = Guid.NewGuid();
        Code = code.Trim();
        Name = name.Trim();
        IsActive = true;
        CreatedAtUtc = DateTime.UtcNow;
    }

    public void UpdateDetails(string code, string name)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Department code is required.", nameof(code));

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Department name is required.", nameof(name));

        Code = code.Trim();
        Name = name.Trim();
    }

    public void Deactivate()
    {
        if (IsProcessingDepartment)
            throw new InvalidOperationException(
                "The designated processing department cannot be deactivated " +
                "until another department is designated or the designation is " +
                "removed.");

        IsActive = false;
    }

    public void Activate()
    {
        IsActive = true;
    }

    public void DesignateAsProcessingDepartment()
    {
        if (!IsActive)
            throw new InvalidOperationException(
                "Only an active department can be designated as the processing " +
                "department.");

        IsProcessingDepartment = true;
    }

    public void RemoveProcessingDepartmentDesignation()
    {
        IsProcessingDepartment = false;
    }
}
