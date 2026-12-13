namespace BuildingBlocks.Application.Security;

/// <summary>
/// Resolves and caches the access context for the current request.
/// </summary>
public interface IAccessContextProvider
{
    /// <summary>
    /// Returns the current user's access context, or <see langword="null"/>
    /// when the request is not authenticated or the account is inactive.
    /// </summary>
    /// <remarks>
    /// A <see langword="null"/> result means the caller must deny the request.
    /// It never means "unrestricted access". Likewise, a context with a
    /// <see langword="null"/> <see cref="AccessContext.DepartmentId"/> must be
    /// treated as having no department-scoped access. Only
    /// <see cref="AccessContext.HasGlobalAccess"/> allows cross-department
    /// access, and it is derived exclusively from the effective permissions.
    /// </remarks>
    Task<AccessContext?> GetAsync(
        CancellationToken cancellationToken = default);
}
