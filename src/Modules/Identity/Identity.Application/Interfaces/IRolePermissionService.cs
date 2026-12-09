using Identity.Application.DTOs.Permissions;
using Identity.Application.DTOs.Roles;

namespace Identity.Application.Interfaces;

public interface IRolePermissionService
{
    Task<IReadOnlyCollection<PermissionResponse>> AssignPermissionsAsync(
        Guid roleId,
        IReadOnlyCollection<Guid> permissionIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<PermissionResponse>> ReplacePermissionsAsync(
        Guid roleId,
        IReadOnlyCollection<Guid> permissionIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<PermissionResponse>> RemovePermissionAsync(
        Guid roleId,
        Guid permissionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<PermissionResponse>> RemoveAllPermissionsAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<PermissionResponse>> GetPermissionsAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RoleResponse>> GetRolesForPermissionAsync(
        Guid permissionId,
        CancellationToken cancellationToken = default);
}
