using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

public sealed class RolePermissionRepository(
    IdentityDbContext dbContext) : IRolePermissionRepository
{
    public Task<bool> RoleExistsAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Roles.AnyAsync(
            role => role.Id == roleId,
            cancellationToken);
    }

    public Task<bool> PermissionExistsAsync(
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Permissions.AnyAsync(
            permission => permission.Id == permissionId,
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<Guid>>
        GetExistingPermissionIdsAsync(
            IReadOnlyCollection<Guid> permissionIds,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permissionIds);

        if (permissionIds.Count == 0)
        {
            return Array.Empty<Guid>();
        }

        return await dbContext.Permissions
            .AsNoTracking()
            .Where(permission => permissionIds.Contains(permission.Id))
            .Select(permission => permission.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<Guid>>
        GetAssignedPermissionIdsAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
    {
        return await dbContext.RolePermissions
            .AsNoTracking()
            .Where(assignment => assignment.RoleId == roleId)
            .Select(assignment => assignment.PermissionId)
            .ToListAsync(cancellationToken);
    }

    public async Task AddRangeAsync(
        IReadOnlyCollection<RolePermission> rolePermissions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rolePermissions);

        if (rolePermissions.Count == 0)
        {
            return;
        }

        await dbContext.RolePermissions.AddRangeAsync(
            rolePermissions, cancellationToken);
    }

    public async Task RemoveRangeAsync(
        Guid roleId,
        IReadOnlyCollection<Guid> permissionIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permissionIds);

        if (permissionIds.Count == 0)
        {
            return;
        }

        var assignments = await dbContext.RolePermissions
            .Where(assignment =>
                assignment.RoleId == roleId &&
                permissionIds.Contains(assignment.PermissionId))
            .ToListAsync(cancellationToken);

        if (assignments.Count > 0)
        {
            dbContext.RolePermissions.RemoveRange(assignments);
        }
    }

    public async Task RemoveAllForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var assignments = await dbContext.RolePermissions
            .Where(assignment => assignment.RoleId == roleId)
            .ToListAsync(cancellationToken);

        if (assignments.Count > 0)
        {
            dbContext.RolePermissions.RemoveRange(assignments);
        }
    }

    public async Task<bool> RemoveAsync(
        Guid roleId,
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        var assignment = await dbContext.RolePermissions
            .FirstOrDefaultAsync(
                item =>
                    item.RoleId == roleId &&
                    item.PermissionId == permissionId,
                cancellationToken);

        if (assignment is null)
            return false;

        dbContext.RolePermissions.Remove(assignment);

        return true;
    }

    public async Task<IReadOnlyCollection<Permission>>
        GetPermissionsForRoleAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
    {
        return await dbContext.RolePermissions
            .AsNoTracking()
            .Where(assignment => assignment.RoleId == roleId)
            .Select(assignment => assignment.Permission)
            .OrderBy(permission => permission.Code)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<Role>>
        GetRolesForPermissionAsync(
            Guid permissionId,
            CancellationToken cancellationToken = default)
    {
        return await dbContext.RolePermissions
            .AsNoTracking()
            .Where(assignment =>
                assignment.PermissionId == permissionId)
            .Select(assignment => assignment.Role)
            .OrderBy(role => role.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            var result = await operation(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
