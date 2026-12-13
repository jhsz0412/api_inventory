namespace Identity.Application.Interfaces;

public interface IEmployeeAccountLookup
{
    Task<bool> IsActiveEmployeeAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the current department of an active employee, or
    /// <see langword="null"/> when the employee is missing or inactive.
    /// </summary>
    Task<Guid?> GetActiveDepartmentIdAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default);
}