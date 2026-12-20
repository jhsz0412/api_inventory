using BuildingBlocks.Application.Notifications;
using BuildingBlocks.Application.Security;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notifications.Application.Services;
using Notifications.Domain.Enums;
using Notifications.Infrastructure.Persistence;
using Notifications.Infrastructure.Persistence.Repositories;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Notifications;

/// <summary>
/// Verifies administrative notification routing: only active System
/// Administrator employees receive an alert, inactive employees/users,
/// non-administrators, the acting administrator and the deactivated employee
/// are excluded, and a repeated event never creates duplicates.
/// </summary>
public class SystemNotificationDispatcherTests
{
    [Fact]
    public async Task EmployeeDeactivated_NotifiesOnlyActiveAdministrators_Once()
    {
        await using var app = await SystemNotificationTestApp.CreateAsync();
        var notification = new SystemNotification(
            SystemNotificationKind.EmployeeDeactivated,
            Guid.NewGuid(),
            "Employee EMP-0001 (Target Employee) was deactivated.",
            "/organization/employees",
            DepartmentId: app.DepartmentId,
            TargetEmployeeId: app.TargetEmployeeId);

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);

        var firstAdmin = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.ActiveAdminEmployeeId);
        Assert.Equal(app.ActiveAdminUserId, firstAdmin.RecipientUserId);
        Assert.Equal(NotificationType.EmployeeDeactivated, firstAdmin.Type);
        Assert.Equal(NotificationSeverity.Standard, firstAdmin.Severity);
        Assert.Equal("Employee deactivated", firstAdmin.Title);
        Assert.Equal("/organization/employees", firstAdmin.Route);
        Assert.Equal(app.DepartmentId, firstAdmin.DepartmentId);
        Assert.Contains("Target Employee", firstAdmin.Message);

        Assert.Contains(
            sent,
            item => item.RecipientEmployeeId == app.SecondAdminEmployeeId);

        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ActorAdminEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.TargetEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveEmployeeAdminId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveUserAdminId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.NonAdminEmployeeId);
    }

    [Fact]
    public async Task RolePermissionChanged_NotifiesOnlyActiveAdministrators_Once()
    {
        await using var app = await SystemNotificationTestApp.CreateAsync();
        var notification = new SystemNotification(
            SystemNotificationKind.RolePermissionChanged,
            Guid.NewGuid(),
            "Role permissions were updated.",
            "/organization/roles",
            RoleId: Guid.NewGuid());

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);

        var firstAdmin = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.ActiveAdminEmployeeId);
        Assert.Equal(NotificationType.RolePermissionChanged, firstAdmin.Type);
        Assert.Equal(NotificationSeverity.Standard, firstAdmin.Severity);
        Assert.Equal("Role or permission changed", firstAdmin.Title);
        Assert.Equal("/organization/roles", firstAdmin.Route);
        Assert.Equal("Role permissions were updated.", firstAdmin.Message);
        Assert.Null(firstAdmin.DepartmentId);

        Assert.Contains(
            sent,
            item => item.RecipientEmployeeId == app.SecondAdminEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ActorAdminEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveEmployeeAdminId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveUserAdminId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.NonAdminEmployeeId);
    }

    private sealed class FixedActorAccessContextProvider(Guid userId, Guid employeeId)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<AccessContext?>(new AccessContext(
                userId,
                employeeId,
                Guid.NewGuid(),
                [AccessPermissions.DataGlobalRead],
                isSystemAdministrator: true));
    }

    private sealed class SystemNotificationTestApp : IAsyncDisposable
    {
        private readonly IdentityDbContext _identityDb;
        private readonly OrganizationDbContext _organizationDb;

        private SystemNotificationTestApp(
            NotificationsDbContext notificationsDb,
            IdentityDbContext identityDb,
            OrganizationDbContext organizationDb,
            NotificationServiceTests.RecordingPublisher publisher,
            SystemNotificationDispatcher dispatcher,
            Guid departmentId,
            Guid activeAdminEmployeeId,
            Guid activeAdminUserId,
            Guid secondAdminEmployeeId,
            Guid actorAdminEmployeeId,
            Guid targetEmployeeId,
            Guid inactiveEmployeeAdminId,
            Guid inactiveUserAdminId,
            Guid nonAdminEmployeeId)
        {
            Db = notificationsDb;
            _identityDb = identityDb;
            _organizationDb = organizationDb;
            Publisher = publisher;
            Dispatcher = dispatcher;
            DepartmentId = departmentId;
            ActiveAdminEmployeeId = activeAdminEmployeeId;
            ActiveAdminUserId = activeAdminUserId;
            SecondAdminEmployeeId = secondAdminEmployeeId;
            ActorAdminEmployeeId = actorAdminEmployeeId;
            TargetEmployeeId = targetEmployeeId;
            InactiveEmployeeAdminId = inactiveEmployeeAdminId;
            InactiveUserAdminId = inactiveUserAdminId;
            NonAdminEmployeeId = nonAdminEmployeeId;
        }

        public NotificationsDbContext Db { get; }

        public NotificationServiceTests.RecordingPublisher Publisher { get; }

        public SystemNotificationDispatcher Dispatcher { get; }

        public Guid DepartmentId { get; }

        public Guid ActiveAdminEmployeeId { get; }

        public Guid ActiveAdminUserId { get; }

        public Guid SecondAdminEmployeeId { get; }

        public Guid ActorAdminEmployeeId { get; }

        public Guid TargetEmployeeId { get; }

        public Guid InactiveEmployeeAdminId { get; }

        public Guid InactiveUserAdminId { get; }

        public Guid NonAdminEmployeeId { get; }

        public static async Task<SystemNotificationTestApp> CreateAsync()
        {
            var notificationsDb = new NotificationsDbContext(
                new DbContextOptionsBuilder<NotificationsDbContext>()
                    .UseInMemoryDatabase($"system-notifications-{Guid.NewGuid():N}")
                    .Options);
            var identityDb = new IdentityDbContext(
                new DbContextOptionsBuilder<IdentityDbContext>()
                    .UseInMemoryDatabase($"system-identity-{Guid.NewGuid():N}")
                    .Options);
            var organizationDb = new OrganizationDbContext(
                new DbContextOptionsBuilder<OrganizationDbContext>()
                    .UseInMemoryDatabase($"system-organization-{Guid.NewGuid():N}")
                    .Options);

            var administratorRole = new Role
            {
                Name = ApprovalNotificationDispatcher.SystemAdministratorRoleName
            };
            var employeeRole = new Role { Name = "Employee" };
            identityDb.Roles.AddRange(administratorRole, employeeRole);

            var departmentId = Guid.NewGuid();
            var activeAdminEmployeeId = AddEmployee(
                departmentId, administratorRole);
            var secondAdminEmployeeId = AddEmployee(
                departmentId, administratorRole);
            var actorAdminEmployeeId = AddEmployee(
                departmentId, administratorRole);
            var targetEmployeeId = AddEmployee(
                departmentId, administratorRole, activeEmployee: false);
            var inactiveEmployeeAdminId = AddEmployee(
                departmentId, administratorRole, activeEmployee: false);
            var inactiveUserAdminId = AddEmployee(
                departmentId, administratorRole, activeUser: false);
            var nonAdminEmployeeId = AddEmployee(departmentId, employeeRole);

            await identityDb.SaveChangesAsync();
            await organizationDb.SaveChangesAsync();

            var actorUserId = identityDb.Users
                .Local
                .Single(user => user.EmployeeId == actorAdminEmployeeId)
                .Id;
            var publisher = new NotificationServiceTests.RecordingPublisher();
            var directory = new NotificationRecipientDirectory(
                identityDb, organizationDb);
            var notificationService = new NotificationService(
                new NotificationRepository(notificationsDb),
                directory,
                publisher);
            var dispatcher = new SystemNotificationDispatcher(
                notificationService,
                directory,
                new FixedActorAccessContextProvider(
                    actorUserId, actorAdminEmployeeId),
                NullLogger<SystemNotificationDispatcher>.Instance);

            return new SystemNotificationTestApp(
                notificationsDb,
                identityDb,
                organizationDb,
                publisher,
                dispatcher,
                departmentId,
                activeAdminEmployeeId,
                identityDb.Users
                    .Local
                    .Single(user => user.EmployeeId == activeAdminEmployeeId)
                    .Id,
                secondAdminEmployeeId,
                actorAdminEmployeeId,
                targetEmployeeId,
                inactiveEmployeeAdminId,
                inactiveUserAdminId,
                nonAdminEmployeeId);

            Guid AddEmployee(
                Guid department,
                Role role,
                bool activeEmployee = true,
                bool activeUser = true)
            {
                var number = Guid.NewGuid().ToString("N")[..12];
                var employee = new Employee(
                    number,
                    "Test",
                    "Employee",
                    department);

                if (!activeEmployee)
                    employee.Deactivate();

                organizationDb.Employees.Add(employee);

                var user = new User
                {
                    EmployeeId = employee.Id,
                    UserName = number,
                    IsActive = activeUser
                };

                identityDb.Users.Add(user);
                identityDb.UserRoles.Add(new UserRole
                {
                    UserId = user.Id,
                    RoleId = role.Id
                });

                return employee.Id;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await _identityDb.DisposeAsync();
            await _organizationDb.DisposeAsync();
        }
    }
}
