using Planning.Domain.Enums;

namespace Planning.Domain.Entities;

public sealed class FiscalYear
{
    public Guid Id { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }

    public FiscalYearStatus Status { get; private set; } = FiscalYearStatus.Open;

    public bool IsActive { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public bool IsOpen => Status == FiscalYearStatus.Open && IsActive;

    private FiscalYear()
    {
    }

    public FiscalYear(
        string name,
        DateOnly startDate,
        DateOnly endDate)
        : this(
            BuildDefaultCode(startDate),
            name,
            startDate,
            endDate)
    {
    }

    public FiscalYear(
        string code,
        string name,
        DateOnly startDate,
        DateOnly endDate)
    {
        Validate(code, name, startDate, endDate);

        Id = Guid.NewGuid();
        Code = NormalizeCode(code);
        Name = name.Trim();
        StartDate = startDate;
        EndDate = endDate;
        Status = FiscalYearStatus.Open;
        IsActive = true;
        CreatedAtUtc = DateTime.UtcNow;
        UpdatedAtUtc = CreatedAtUtc;
    }

    public void UpdateDetails(
        string code,
        string name,
        DateOnly startDate,
        DateOnly endDate)
    {
        Validate(code, name, startDate, endDate);

        Code = NormalizeCode(code);
        Name = name.Trim();
        StartDate = startDate;
        EndDate = endDate;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Open()
    {
        var wasClosed = Status == FiscalYearStatus.Closed || !IsActive;

        Status = FiscalYearStatus.Open;
        IsActive = true;

        if (wasClosed)
            UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Close()
    {
        var wasOpen = Status == FiscalYearStatus.Open || IsActive;

        Status = FiscalYearStatus.Closed;
        IsActive = false;

        if (wasOpen)
            UpdatedAtUtc = DateTime.UtcNow;
    }

    // Kept for callers that already use the original activate/deactivate API.
    public void Activate() => Open();

    public void Deactivate() => Close();

    private static string BuildDefaultCode(DateOnly startDate) =>
        $"FY-{startDate.Year}";

    private static string NormalizeCode(string code) =>
        code.Trim().ToUpperInvariant();

    private static void Validate(
        string code,
        string name,
        DateOnly startDate,
        DateOnly endDate)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException(
                "Fiscal year code is required.", nameof(code));

        if (code.Trim().Length > 30)
            throw new ArgumentException(
                "Fiscal year code cannot exceed 30 characters.",
                nameof(code));

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException(
                "Fiscal year name is required.", nameof(name));

        if (name.Trim().Length > 100)
            throw new ArgumentException(
                "Fiscal year name cannot exceed 100 characters.",
                nameof(name));

        if (endDate <= startDate)
            throw new ArgumentException(
                "Fiscal year end date must be later than its start date.");
    }
}
