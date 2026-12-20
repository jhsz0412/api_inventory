using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Notifications.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Resolves the active Identity user for an employee and the active employees
/// that hold a named role. The Notifications module never references the
/// Identity DbContext directly; this adapter is the only bridge between the
/// two.
/// </summary>
public sealed class NotificationRecipientDirectory(
    IdentityDbContext identityDbContext)
    : INotificationRecipientDirectory, INotificationRoleRecipientDirectory
{
    public async Task<Guid?> GetActiveUserIdByEmployeeIdAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        if (employeeId == Guid.Empty)
            return null;

        return await identityDbContext.Users
            .AsNoTracking()
            .Where(user =>
                user.EmployeeId == employeeId &&
                user.IsActive)
            .Select(user => (Guid?)user.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetActiveEmployeeIdsByRoleNameAsync(
        string roleName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(roleName))
            return [];

        var normalizedRoleName = roleName.Trim();

        return await (
            from userRole in identityDbContext.UserRoles.AsNoTracking()
            join user in identityDbContext.Users.AsNoTracking()
                on userRole.UserId equals user.Id
            join role in identityDbContext.Roles.AsNoTracking()
                on userRole.RoleId equals role.Id
            where user.IsActive &&
                  user.EmployeeId != Guid.Empty &&
                  role.Name == normalizedRoleName
            select user.EmployeeId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }
}
