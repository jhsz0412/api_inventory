using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IRolePermissionRepository
{
    Task<bool> RoleExistsAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<bool> PermissionExistsAsync(
        Guid permissionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Guid>> GetExistingPermissionIdsAsync(
        IReadOnlyCollection<Guid> permissionIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Guid>> GetAssignedPermissionIdsAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task AddRangeAsync(
        IReadOnlyCollection<RolePermission> rolePermissions,
        CancellationToken cancellationToken = default);

    Task RemoveRangeAsync(
        Guid roleId,
        IReadOnlyCollection<Guid> permissionIds,
        CancellationToken cancellationToken = default);

    Task RemoveAllForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<bool> RemoveAsync(
        Guid roleId,
        Guid permissionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Permission>> GetPermissionsForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Role>> GetRolesForPermissionAsync(
        Guid permissionId,
        CancellationToken cancellationToken = default);

    Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
