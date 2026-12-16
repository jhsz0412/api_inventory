namespace Delivery.Application.Contracts;

/// <summary>
/// Resolves the single designated centralized processing department from
/// Organization data. A null result means no department is designated.
/// </summary>
public interface IProcessingDepartmentDirectory
{
    Task<Guid?> GetProcessingDepartmentIdAsync(
        CancellationToken cancellationToken = default);
}
