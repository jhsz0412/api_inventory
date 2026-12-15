namespace Planning.Application.Contracts;

/// <summary>
/// Planning-side contract for reading employee identity without referencing the
/// Organization module directly. Used to show who performed a PPMP action
/// instead of displaying a raw employee id.
/// </summary>
public interface IPlanningEmployeeLookup
{
    Task<IReadOnlyDictionary<Guid, PlanningEmployeeInfo>> GetByIdsAsync(
        IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default);
}

public sealed record PlanningEmployeeInfo(
    Guid EmployeeId,
    string EmployeeNumber,
    string FirstName,
    string? MiddleName,
    string LastName,
    bool IsActive)
{
    public string DisplayName =>
        string.Join(
            " ",
            new[] { FirstName, MiddleName, LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
}
