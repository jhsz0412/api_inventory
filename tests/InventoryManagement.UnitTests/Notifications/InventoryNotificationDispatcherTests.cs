using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Inventory.Application.Contracts;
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
/// Verifies the inventory notification routing rules: stock warnings and
/// important adjustments reach only active employees with inventory stock read
/// permission; completed transfers reach only active readers who can also issue
/// or receive stock. Inactive employees/users, unrelated permissions and the
/// acting employee are never notified, and repeated events are deduplicated.
/// </summary>
public class InventoryNotificationDispatcherTests
{
    [Theory]
    [InlineData(InventoryNotificationKind.LowStock, NotificationType.InventoryLowStock, NotificationSeverity.Standard, "Low stock warning")]
    [InlineData(InventoryNotificationKind.OutOfStock, NotificationType.InventoryOutOfStock, NotificationSeverity.Critical, "Out of stock warning")]
    [InlineData(InventoryNotificationKind.StockAdjustmentCompleted, NotificationType.InventoryStockAdjustmentCompleted, NotificationSeverity.Standard, "Stock adjustment completed")]
    public async Task StockWarningAndAdjustment_NotifiesOnlyAuthorizedInventoryReaders_Once(
        InventoryNotificationKind kind,
        NotificationType expectedType,
        NotificationSeverity expectedSeverity,
        string expectedTitle)
    {
        await using var app = await InventoryNotificationTestApp.CreateAsync();
        var notification = app.Notification(kind);

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(3, sent.Count);

        var reader = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.ReaderEmployeeId);
        Assert.Equal(app.ReaderUserId, reader.RecipientUserId);
        Assert.Equal(expectedType, reader.Type);
        Assert.Equal(expectedSeverity, reader.Severity);
        Assert.Equal(expectedTitle, reader.Title);
        Assert.Equal(InventoryNotificationDispatcher.InventoryStockRoute, reader.Route);
        Assert.Contains("ITEM-001", reader.Message);
        Assert.Contains("Low stock item", reader.Message);
        Assert.Null(reader.DepartmentId);

        Assert.Contains(
            sent,
            item => item.RecipientEmployeeId == app.IssuerEmployeeId);
        Assert.Contains(
            sent,
            item => item.RecipientEmployeeId == app.ReceiverEmployeeId);

        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ActorEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveEmployeeReaderId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveUserReaderId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.UnrelatedPermissionEmployeeId);
    }

    [Fact]
    public async Task StockTransfer_NotifiesOnlyReadersWhoCanIssueOrReceive_Once()
    {
        await using var app = await InventoryNotificationTestApp.CreateAsync();
        var notification = app.Notification(
            InventoryNotificationKind.StockTransferCompleted);

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);

        var issuer = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.IssuerEmployeeId);
        Assert.Equal(NotificationType.InventoryStockTransferCompleted, issuer.Type);
        Assert.Equal(NotificationSeverity.Standard, issuer.Severity);
        Assert.Equal("Stock transfer completed", issuer.Title);
        Assert.Equal(InventoryNotificationDispatcher.InventoryStockRoute, issuer.Route);
        Assert.Contains("TR-2026-001", issuer.Message);
        Assert.Contains("Warehouse A - Bin A", issuer.Message);
        Assert.Contains("Warehouse A - Bin B", issuer.Message);

        Assert.Contains(
            sent,
            item => item.RecipientEmployeeId == app.ReceiverEmployeeId);

        // A reader who can neither issue nor receive stock is not told about
        // completed transfers, and neither are inactive or unrelated users.
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ReaderEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ActorEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveEmployeeReaderId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveUserReaderId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.UnrelatedPermissionEmployeeId);
    }

    [Fact]
    public async Task LowStockMessage_IncludesRemainingAndReorderQuantities()
    {
        await using var app = await InventoryNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyAsync(
            app.Notification(InventoryNotificationKind.LowStock));

        var notification = Assert.Single(
            app.Publisher.Published,
            item => item.RecipientEmployeeId == app.ReaderEmployeeId);
        Assert.Contains("5 remaining", notification.Message);
        Assert.Contains("reorder level 10", notification.Message);
    }

    [Fact]
    public async Task OutOfStockMessage_IsCriticalAndIncludesZeroRemaining()
    {
        await using var app = await InventoryNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyAsync(
            app.Notification(InventoryNotificationKind.OutOfStock));

        var notification = Assert.Single(
            app.Publisher.Published,
            item => item.RecipientEmployeeId == app.ReaderEmployeeId);
        Assert.Equal(NotificationSeverity.Critical, notification.Severity);
        Assert.Contains("0 remaining", notification.Message);
    }

    private sealed class InventoryNotificationTestApp : IAsyncDisposable
    {
        private readonly IdentityDbContext _identityDb;
        private readonly OrganizationDbContext _organizationDb;

        private InventoryNotificationTestApp(
            NotificationsDbContext notificationsDb,
            IdentityDbContext identityDb,
            OrganizationDbContext organizationDb,
            NotificationServiceTests.RecordingPublisher publisher,
            InventoryNotificationDispatcher dispatcher,
            Guid actorEmployeeId,
            Guid readerEmployeeId,
            Guid readerUserId,
            Guid issuerEmployeeId,
            Guid receiverEmployeeId,
            Guid inactiveEmployeeReaderId,
            Guid inactiveUserReaderId,
            Guid unrelatedPermissionEmployeeId)
        {
            Db = notificationsDb;
            _identityDb = identityDb;
            _organizationDb = organizationDb;
            Publisher = publisher;
            Dispatcher = dispatcher;
            ActorEmployeeId = actorEmployeeId;
            ReaderEmployeeId = readerEmployeeId;
            ReaderUserId = readerUserId;
            IssuerEmployeeId = issuerEmployeeId;
            ReceiverEmployeeId = receiverEmployeeId;
            InactiveEmployeeReaderId = inactiveEmployeeReaderId;
            InactiveUserReaderId = inactiveUserReaderId;
            UnrelatedPermissionEmployeeId = unrelatedPermissionEmployeeId;
        }

        public NotificationsDbContext Db { get; }

        public NotificationServiceTests.RecordingPublisher Publisher { get; }

        public InventoryNotificationDispatcher Dispatcher { get; }

        public Guid ActorEmployeeId { get; }

        public Guid ReaderEmployeeId { get; }

        public Guid ReaderUserId { get; }

        public Guid IssuerEmployeeId { get; }

        public Guid ReceiverEmployeeId { get; }

        public Guid InactiveEmployeeReaderId { get; }

        public Guid InactiveUserReaderId { get; }

        public Guid UnrelatedPermissionEmployeeId { get; }

        public static async Task<InventoryNotificationTestApp> CreateAsync()
        {
            var notificationsDb = new NotificationsDbContext(
                new DbContextOptionsBuilder<NotificationsDbContext>()
                    .UseInMemoryDatabase($"inventory-notifications-{Guid.NewGuid():N}")
                    .Options);
            var identityDb = new IdentityDbContext(
                new DbContextOptionsBuilder<IdentityDbContext>()
                    .UseInMemoryDatabase($"inventory-identity-{Guid.NewGuid():N}")
                    .Options);
            var organizationDb = new OrganizationDbContext(
                new DbContextOptionsBuilder<OrganizationDbContext>()
                    .UseInMemoryDatabase($"inventory-organization-{Guid.NewGuid():N}")
                    .Options);

            var read = new Permission { Code = "inventory.stock.read" };
            var issue = new Permission { Code = "inventory.stock.issue" };
            var receive = new Permission { Code = "inventory.stock.receive" };
            var unrelated = new Permission { Code = "requisitions.read" };
            var readerRole = new Role { Name = "Inventory Reader" };
            var issuerRole = new Role { Name = "Inventory Issuer" };
            var receiverRole = new Role { Name = "Inventory Receiver" };
            var unrelatedRole = new Role { Name = "Requisition Reader" };

            identityDb.Permissions.AddRange(read, issue, receive, unrelated);
            identityDb.Roles.AddRange(
                readerRole,
                issuerRole,
                receiverRole,
                unrelatedRole);
            identityDb.RolePermissions.AddRange(
                new RolePermission
                {
                    RoleId = readerRole.Id,
                    PermissionId = read.Id
                },
                new RolePermission
                {
                    RoleId = issuerRole.Id,
                    PermissionId = read.Id
                },
                new RolePermission
                {
                    RoleId = issuerRole.Id,
                    PermissionId = issue.Id
                },
                new RolePermission
                {
                    RoleId = receiverRole.Id,
                    PermissionId = read.Id
                },
                new RolePermission
                {
                    RoleId = receiverRole.Id,
                    PermissionId = receive.Id
                },
                new RolePermission
                {
                    RoleId = unrelatedRole.Id,
                    PermissionId = unrelated.Id
                });

            var departmentId = Guid.NewGuid();
            var actorEmployeeId = AddEmployee(departmentId, issuerRole);
            var readerEmployeeId = AddEmployee(departmentId, readerRole);
            var issuerEmployeeId = AddEmployee(departmentId, issuerRole);
            var receiverEmployeeId = AddEmployee(departmentId, receiverRole);
            var inactiveEmployeeReaderId = AddEmployee(
                departmentId, readerRole, activeEmployee: false);
            var inactiveUserReaderId = AddEmployee(
                departmentId, readerRole, activeUser: false);
            var unrelatedPermissionEmployeeId = AddEmployee(
                departmentId, unrelatedRole);

            await identityDb.SaveChangesAsync();
            await organizationDb.SaveChangesAsync();

            var publisher = new NotificationServiceTests.RecordingPublisher();
            var directory = new NotificationRecipientDirectory(
                identityDb,
                organizationDb);
            var notificationService = new NotificationService(
                new NotificationRepository(notificationsDb),
                directory,
                publisher);
            var dispatcher = new InventoryNotificationDispatcher(
                notificationService,
                directory,
                NullLogger<InventoryNotificationDispatcher>.Instance);

            return new InventoryNotificationTestApp(
                notificationsDb,
                identityDb,
                organizationDb,
                publisher,
                dispatcher,
                actorEmployeeId,
                readerEmployeeId,
                FindUserId(readerEmployeeId),
                issuerEmployeeId,
                receiverEmployeeId,
                inactiveEmployeeReaderId,
                inactiveUserReaderId,
                unrelatedPermissionEmployeeId);

            Guid FindUserId(Guid employeeId) =>
                identityDb.Users
                    .Local
                    .Single(user => user.EmployeeId == employeeId)
                    .Id;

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

        public InventoryNotification Notification(
            InventoryNotificationKind kind,
            Guid? eventId = null) =>
            kind switch
            {
                InventoryNotificationKind.LowStock => new InventoryNotification(
                    kind,
                    eventId ?? Guid.NewGuid(),
                    Guid.NewGuid(),
                    "ITEM-001",
                    "Low stock item",
                    ActorEmployeeId,
                    QuantityOnHand: 5m,
                    ReorderLevel: 10m),
                InventoryNotificationKind.OutOfStock => new InventoryNotification(
                    kind,
                    eventId ?? Guid.NewGuid(),
                    Guid.NewGuid(),
                    "ITEM-001",
                    "Low stock item",
                    ActorEmployeeId,
                    QuantityOnHand: 0m,
                    ReorderLevel: 10m),
                InventoryNotificationKind.StockTransferCompleted =>
                    new InventoryNotification(
                        kind,
                        eventId ?? Guid.NewGuid(),
                        Guid.NewGuid(),
                        "ITEM-001",
                        "Low stock item",
                        ActorEmployeeId,
                        QuantityChanged: 5m,
                        SourceLocation: "Warehouse A - Bin A",
                        DestinationLocation: "Warehouse A - Bin B",
                        ReferenceNumber: "TR-2026-001"),
                InventoryNotificationKind.StockAdjustmentCompleted =>
                    new InventoryNotification(
                        kind,
                        eventId ?? Guid.NewGuid(),
                        Guid.NewGuid(),
                        "ITEM-001",
                        "Low stock item",
                        ActorEmployeeId,
                        PreviousQuantity: 10m,
                        NewQuantity: 4m,
                        StorageLocation: "Warehouse A - Bin A",
                        Detail: "Cycle count"),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await _identityDb.DisposeAsync();
            await _organizationDb.DisposeAsync();
        }
    }
}
