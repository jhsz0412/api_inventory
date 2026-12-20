using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Notifications.Application.Contracts;
using Organization.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Resolves the active Identity user for an employee and the active employees
/// that hold a named role. The Notifications module never references the
/// Identity DbContext directly; this adapter is the only bridge between the
/// two.
/// </summary>
public sealed class NotificationRecipientDirectory(
    IdentityDbContext identityDbContext,
    OrganizationDbContext organizationDbContext)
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
    public Task<bool> CanApproveRequisitionAsync(Guid employeeId, CancellationToken cancellationToken) =>
        identityDbContext.Users.AsNoTracking().AnyAsync(user =>
            user.EmployeeId == employeeId && user.IsActive &&
            UsersWithPermission("requisitions.approve").Contains(user.Id), cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetFulfillmentAcceptorsAsync(
        Guid departmentId, CancellationToken cancellationToken)
    {
        var employees = await organizationDbContext.Employees.AsNoTracking()
            .Where(employee => employee.DepartmentId == departmentId && employee.IsActive)
            .Select(employee => employee.Id)
            .ToArrayAsync(cancellationToken);

        var readers = UsersWithPermission("fulfillment.read");
        var acceptors = UsersWithPermission("fulfillment.accept");
        return await identityDbContext.Users.AsNoTracking()
            .Where(user => user.IsActive && employees.Contains(user.EmployeeId) &&
                readers.Contains(user.Id) && acceptors.Contains(user.Id))
            .Select(user => user.EmployeeId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Guid> UsersWithPermission(string code) =>
        from assignment in identityDbContext.UserRoles
        join grant in identityDbContext.RolePermissions on assignment.RoleId equals grant.RoleId
        join permission in identityDbContext.Permissions on grant.PermissionId equals permission.Id
        where permission.Code == code
        select assignment.UserId;
}
