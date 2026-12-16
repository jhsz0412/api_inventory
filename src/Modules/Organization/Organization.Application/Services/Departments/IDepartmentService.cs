using Organization.Application.DTOs.Departments;

namespace Organization.Application.Services.Departments;

public interface IDepartmentService
{
    Task<IReadOnlyList<DepartmentResponse>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<DepartmentResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<DepartmentResponse> CreateAsync(
        CreateDepartmentRequest request,
        CancellationToken cancellationToken = default);

    Task<DepartmentResponse?> UpdateAsync(
        Guid id,
        UpdateDepartmentRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> SetStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the single designated centralized processing department, or
    /// <see langword="null"/> when no active department is designated.
    /// </summary>
    Task<DepartmentResponse?> GetProcessingDepartmentAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Designates or removes the single centralized processing department.
    /// Designating a department clears any previous designation so only one
    /// department is ever designated.
    /// </summary>
    Task<DepartmentResponse?> SetProcessingDepartmentAsync(
        Guid id,
        bool isProcessingDepartment,
        CancellationToken cancellationToken = default);
}
