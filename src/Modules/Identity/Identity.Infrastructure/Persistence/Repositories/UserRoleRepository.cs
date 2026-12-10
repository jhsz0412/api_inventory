using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

public sealed class UserRoleRepository : IUserRoleRepository
{
    private readonly IdentityDbContext _dbContext;

    public UserRoleRepository(IdentityDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<bool> UserExistsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Users.AnyAsync(
            user => user.Id == userId,
            cancellationToken);
    }

    public Task<bool> RoleExistsAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Roles.AnyAsync(
            role => role.Id == roleId,
            cancellationToken);
    }

    public Task<bool> AssignmentExistsAsync(
        Guid userId,
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.UserRoles.AnyAsync(
            assignment =>
                assignment.UserId == userId &&
                assignment.RoleId == roleId,
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<Guid>>
        GetExistingRoleIdsAsync(
            IReadOnlyCollection<Guid> roleIds,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roleIds);

        if (roleIds.Count == 0)
        {
            return Array.Empty<Guid>();
        }

        return await _dbContext.Roles
            .AsNoTracking()
            .Where(role => roleIds.Contains(role.Id))
            .Select(role => role.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<Guid>>
        GetAssignedRoleIdsAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserRoles
            .AsNoTracking()
            .Where(assignment => assignment.UserId == userId)
            .Select(assignment => assignment.RoleId)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(
        UserRole userRole,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userRole);

        await _dbContext.UserRoles.AddAsync(
            userRole,
            cancellationToken);
    }

    public async Task AddRangeAsync(
        IReadOnlyCollection<UserRole> userRoles,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userRoles);

        if (userRoles.Count == 0)
        {
            return;
        }

        await _dbContext.UserRoles.AddRangeAsync(
            userRoles, cancellationToken);
    }

    public async Task<bool> RemoveAsync(
        Guid userId,
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var assignment = await _dbContext.UserRoles
            .FirstOrDefaultAsync(
                item =>
                    item.UserId == userId &&
                    item.RoleId == roleId,
                cancellationToken);

        if (assignment is null)
            return false;

        _dbContext.UserRoles.Remove(assignment);

        return true;
    }

    public async Task RemoveRangeAsync(
        Guid userId,
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roleIds);

        if (roleIds.Count == 0)
        {
            return;
        }

        var assignments = await _dbContext.UserRoles
            .Where(assignment =>
                assignment.UserId == userId &&
                roleIds.Contains(assignment.RoleId))
            .ToListAsync(cancellationToken);

        if (assignments.Count > 0)
        {
            _dbContext.UserRoles.RemoveRange(assignments);
        }
    }

    public async Task RemoveAllForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var assignments = await _dbContext.UserRoles
            .Where(assignment => assignment.UserId == userId)
            .ToListAsync(cancellationToken);

        if (assignments.Count > 0)
        {
            _dbContext.UserRoles.RemoveRange(assignments);
        }
    }

    public async Task<IReadOnlyCollection<Role>> GetRolesForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserRoles
            .AsNoTracking()
            .Where(assignment => assignment.UserId == userId)
            .Select(assignment => assignment.Role)
            .OrderBy(role => role.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<User>> GetUsersForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserRoles
            .AsNoTracking()
            .Where(assignment => assignment.RoleId == roleId)
            .Select(assignment => assignment.User)
            .OrderBy(user => user.UserName)
            .ToListAsync(cancellationToken);
    }

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync(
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
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
