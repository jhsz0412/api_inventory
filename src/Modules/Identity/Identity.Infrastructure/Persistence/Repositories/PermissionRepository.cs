using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

public sealed class PermissionRepository(
    IdentityDbContext dbContext) : IPermissionRepository
{
    public Task<bool> ExistsByCodeAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Permissions.AnyAsync(
            permission => permission.Code == code,
            cancellationToken);
    }

    public Task<bool> ExistsByCodeForOtherPermissionAsync(
        string code,
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Permissions.AnyAsync(
            permission =>
                permission.Id != permissionId &&
                permission.Code == code,
            cancellationToken);
    }

    public async Task AddAsync(
        Permission permission,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permission);

        await dbContext.Permissions.AddAsync(
            permission, cancellationToken);
    }

    public async Task<IReadOnlyCollection<Permission>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Permissions
            .AsNoTracking()
            .OrderBy(permission => permission.Code)
            .ToListAsync(cancellationToken);
    }

    public Task<Permission?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Permissions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                permission => permission.Id == id,
                cancellationToken);
    }

    public Task<Permission?> FindByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Permissions
            .FirstOrDefaultAsync(
                permission => permission.Id == id,
                cancellationToken);
    }

    public Task<bool> IsAssignedToRolesAsync(
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        return dbContext.RolePermissions.AnyAsync(
            assignment => assignment.PermissionId == permissionId,
            cancellationToken);
    }

    public Task RemoveAsync(
        Permission permission,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permission);

        dbContext.Permissions.Remove(permission);

        return Task.CompletedTask;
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
