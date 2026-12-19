
using Organization.Application.DTOs.Employees;

namespace Organization.Application.Services.Employees;

public interface IEmployeeService
{
    Task<EmployeeResponse?> GetCurrentAsync(
        CancellationToken cancellationToken = default);

    Task<EmployeeImageResult?> GetCurrentProfilePictureAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns only the employees the current caller is allowed to see.
    /// Callers with <c>data.global.read</c> see every employee; other callers
    /// see only employees in their own department. A missing access context or
    /// a missing department yields no employees.
    /// </summary>
    Task<IReadOnlyList<EmployeeResponse>> GetVisibleAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns an employee only when the current caller is allowed to see it.
    /// A <see langword="null"/> result is returned when the employee does not
    /// exist or is outside the caller's visibility, so the caller cannot tell
    /// the two cases apart.
    /// </summary>
    Task<EmployeeResponse?> GetVisibleByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<EmployeeImageResult?> GetVisibleProfilePictureAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<EmployeeImageResult?> GetVisibleSignatureImageAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Unscoped lookup used by server-side integrations (Requisitions and
    /// Approvals) to enrich data for employees outside the caller's department.
    /// This method must not be exposed directly through an API endpoint.
    /// </summary>
    Task<IReadOnlyList<EmployeeResponse>> GetAllAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Unscoped lookup used by server-side integrations. This method must not
    /// be exposed directly through an API endpoint.
    /// </summary>
    Task<EmployeeResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EmployeeResponse>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default);

    Task<EmployeeResponse> CreateAsync(
        CreateEmployeeRequest request,
        CancellationToken cancellationToken = default);

    Task<EmployeeResponse?> UpdateAsync(
        Guid id,
        UpdateEmployeeRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> SetStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default);
}
