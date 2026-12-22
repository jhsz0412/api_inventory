namespace Identity.Application.Interfaces;

public sealed record UserSpreadsheetEmployee(
    string EmployeeNumber, Guid DepartmentId, string FirstName, string? MiddleName, string LastName);

public interface IUserSpreadsheetEmployeeLookup
{
    Task<IReadOnlyDictionary<Guid, UserSpreadsheetEmployee>> GetByIdsAsync(
        IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken);
}
