namespace Organization.Application.Contracts;

/// <summary>
/// Allows the Organization module to invalidate the Identity sessions linked
/// to an employee when the employee's status changes. The Identity module owns
/// the account records, so the implementation lives in the composition root.
/// </summary>
public interface IEmployeeUserAccountSynchronizer
{
    Task InvalidateSessionsAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default);
}
