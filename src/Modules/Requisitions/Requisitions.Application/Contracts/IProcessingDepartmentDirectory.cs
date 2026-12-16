namespace Requisitions.Application.Contracts;

/// <summary>
/// Resolves the single designated centralized processing department from
/// Organization data. A null result means no department is designated, and
/// callers must deny centralized processing access.
/// </summary>
public interface IProcessingDepartmentDirectory
{
    Task<Guid?> GetProcessingDepartmentIdAsync(
        CancellationToken cancellationToken = default);
}
