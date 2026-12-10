using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IUserRoleRepository
{
    Task<bool> UserExistsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> RoleExistsAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<bool> AssignmentExistsAsync(
        Guid userId,
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Guid>> GetExistingRoleIdsAsync(
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Guid>> GetAssignedRoleIdsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        UserRole userRole,
        CancellationToken cancellationToken = default);

    Task AddRangeAsync(
        IReadOnlyCollection<UserRole> userRoles,
        CancellationToken cancellationToken = default);

    Task<bool> RemoveAsync(
        Guid userId,
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task RemoveRangeAsync(
        Guid userId,
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken = default);

    Task RemoveAllForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Role>> GetRolesForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<User>> GetUsersForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
