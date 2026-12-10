using Identity.Application.DTOs.Roles;
using Identity.Application.DTOs.Users;

namespace Identity.Application.Interfaces;

public interface IUserRoleService
{
    Task<IReadOnlyCollection<RoleResponse>> AssignRoleAsync(
        Guid userId,
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RoleResponse>> RemoveRoleAsync(
        Guid userId,
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RoleResponse>> ReplaceRolesAsync(
        Guid userId,
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RoleResponse>> GetRolesForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<UserResponse>> GetUsersForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);
}
