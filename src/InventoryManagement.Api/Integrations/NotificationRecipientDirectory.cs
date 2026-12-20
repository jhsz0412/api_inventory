using BuildingBlocks.Application.Security;
using Identity.Domain.Entities;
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

        var employeeIds = await (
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
            .ToArrayAsync(cancellationToken);

        if (employeeIds.Length == 0)
            return [];

        // Identity user status alone is not enough: the linked employee record
        // must also be active before an administrative alert is delivered.
        return await organizationDbContext.Employees.AsNoTracking()
            .Where(employee =>
                employee.IsActive && employeeIds.Contains(employee.Id))
            .Select(employee => employee.Id)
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

    /// <summary>
    /// Mirrors the requisition read rules: the employee must be active, own an
    /// active user with <c>requisitions.read</c>, and either belong to the
    /// owning department or hold <c>data.global.read</c>.
    /// </summary>
    public async Task<bool> CanViewRequisitionAsync(
        Guid employeeId,
        Guid requisitionDepartmentId,
        CancellationToken cancellationToken = default)
    {
        if (employeeId == Guid.Empty || requisitionDepartmentId == Guid.Empty)
            return false;

        var departmentId = await organizationDbContext.Employees.AsNoTracking()
            .Where(employee => employee.Id == employeeId && employee.IsActive)
            .Select(employee => (Guid?)employee.DepartmentId)
            .FirstOrDefaultAsync(cancellationToken);

        if (departmentId is null)
            return false;

        var userId = await identityDbContext.Users.AsNoTracking()
            .Where(user => user.EmployeeId == employeeId && user.IsActive)
            .Select(user => (Guid?)user.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (userId is null)
            return false;

        if (!await UsersWithPermission("requisitions.read")
                .AnyAsync(id => id == userId.Value, cancellationToken))
            return false;

        if (departmentId.Value == requisitionDepartmentId)
            return true;

        return await UsersWithPermission(AccessPermissions.DataGlobalRead)
            .AnyAsync(id => id == userId.Value, cancellationToken);
    }

    /// <summary>
    /// Active employees of the processing department who own an active user
    /// allowed to read deliveries. Other departments are never included.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> GetDeliveryViewersAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        if (departmentId == Guid.Empty)
            return [];

        var employees = await organizationDbContext.Employees.AsNoTracking()
            .Where(employee => employee.DepartmentId == departmentId && employee.IsActive)
            .Select(employee => employee.Id)
            .ToArrayAsync(cancellationToken);

        if (employees.Length == 0)
            return [];

        var readers = UsersWithPermission("deliveries.read");

        return await identityDbContext.Users.AsNoTracking()
            .Where(user => user.IsActive &&
                user.EmployeeId != Guid.Empty &&
                employees.Contains(user.EmployeeId) &&
                readers.Contains(user.Id))
            .Select(user => user.EmployeeId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Active employees with an active user who currently holds the inventory
    /// stock read permission. Inventory data is shared, so no department filter
    /// applies; inactive employees and inactive users are always excluded.
    /// </summary>
    public Task<IReadOnlyList<Guid>> GetInventoryStockReadersAsync(
        CancellationToken cancellationToken = default)
    {
        var readers = UsersWithPermission("inventory.stock.read");
        var users = identityDbContext.Users.AsNoTracking()
            .Where(user => user.IsActive &&
                user.EmployeeId != Guid.Empty &&
                readers.Contains(user.Id));

        return GetActiveEmployeeIdsAsync(users, cancellationToken);
    }

    /// <summary>
    /// Active employees with an active user who can read stock and act on at
    /// least one side of a transfer: issue from the source or receive at the
    /// destination. There is no warehouse-to-employee assignment in the data
    /// model, so this permission set is the narrowest authorized audience.
    /// </summary>
    public Task<IReadOnlyList<Guid>> GetInventoryTransferRecipientsAsync(
        CancellationToken cancellationToken = default)
    {
        var readers = UsersWithPermission("inventory.stock.read");
        var issuers = UsersWithPermission("inventory.stock.issue");
        var receivers = UsersWithPermission("inventory.stock.receive");
        var users = identityDbContext.Users.AsNoTracking()
            .Where(user => user.IsActive &&
                user.EmployeeId != Guid.Empty &&
                readers.Contains(user.Id) &&
                (issuers.Contains(user.Id) || receivers.Contains(user.Id)));

        return GetActiveEmployeeIdsAsync(users, cancellationToken);
    }

    private async Task<IReadOnlyList<Guid>> GetActiveEmployeeIdsAsync(
        IQueryable<User> users,
        CancellationToken cancellationToken)
    {
        var employeeIds = await users
            .Select(user => user.EmployeeId)
            .Distinct()
            .ToArrayAsync(cancellationToken);

        if (employeeIds.Length == 0)
            return [];

        return await organizationDbContext.Employees.AsNoTracking()
            .Where(employee =>
                employee.IsActive && employeeIds.Contains(employee.Id))
            .Select(employee => employee.Id)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Guid> UsersWithPermission(string code) =>
        from assignment in identityDbContext.UserRoles
        join grant in identityDbContext.RolePermissions on assignment.RoleId equals grant.RoleId
        join permission in identityDbContext.Permissions on grant.PermissionId equals permission.Id
        where permission.Code == code
        select assignment.UserId;
}
