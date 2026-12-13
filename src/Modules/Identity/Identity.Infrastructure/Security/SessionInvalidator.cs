using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Security;

/// <summary>
/// Rotates the security stamp of affected users, which causes the access
/// token validation pipeline to reject their existing access tokens.
/// </summary>
public sealed class SessionInvalidator(
    IdentityDbContext dbContext) : ISessionInvalidator
{
    public Task InvalidateUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException(
                "User ID is required.", nameof(userId));
        }

        return InvalidateAsync(
            dbContext.Users.Where(user => user.Id == userId),
            cancellationToken);
    }

    public Task InvalidateForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        if (roleId == Guid.Empty)
        {
            throw new ArgumentException(
                "Role ID is required.", nameof(roleId));
        }

        return InvalidateAsync(
            dbContext.Users.Where(user =>
                user.UserRoles.Any(assignment =>
                    assignment.RoleId == roleId)),
            cancellationToken);
    }

    public Task InvalidateForPermissionAsync(
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        if (permissionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Permission ID is required.", nameof(permissionId));
        }

        return InvalidateAsync(
            dbContext.Users.Where(user =>
                user.UserRoles.Any(assignment =>
                    assignment.Role.RolePermissions.Any(rolePermission =>
                        rolePermission.PermissionId == permissionId))),
            cancellationToken);
    }

    private async Task InvalidateAsync(
        IQueryable<User> users,
        CancellationToken cancellationToken)
    {
        var affectedUsers = await users.ToListAsync(cancellationToken);

        if (affectedUsers.Count == 0)
        {
            return;
        }

        foreach (var user in affectedUsers)
        {
            user.InvalidateSessions();
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
