using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notifications.Application.DTOs;
using Notifications.Application.Services;
using Notifications.Domain.Enums;
using Notifications.Infrastructure.Persistence;
using Notifications.Infrastructure.Persistence.Repositories;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;
using Requisitions.Infrastructure.Persistence.Repositories;
using global::Delivery.Application.Contracts;

namespace InventoryManagement.UnitTests.Notifications;

/// <summary>
/// Verifies the delivery notification routing rules: delivery milestones go to
/// the requisition creator and designated recipient only when they can still
/// view the requisition; cancellation adds the processing department's active
/// delivery readers; recovery notifies the creator and those processing
/// viewers without telling the recipient. Other departments, inactive users,
/// missing permissions and the acting employee are never notified, and
/// repeated events do not create duplicates.
/// </summary>
public class DeliveryNotificationDispatcherTests
{
    [Theory]
    [InlineData(DeliveryNotificationKind.Created, NotificationType.DeliveryCreated, "Delivery created")]
    [InlineData(DeliveryNotificationKind.PreparationStarted, NotificationType.DeliveryPreparationStarted, "Delivery preparation started")]
    [InlineData(DeliveryNotificationKind.ReadyForDispatch, NotificationType.DeliveryReadyForDispatch, "Delivery ready for dispatch")]
    [InlineData(DeliveryNotificationKind.Dispatched, NotificationType.DeliveryDispatched, "Delivery dispatched")]
    [InlineData(DeliveryNotificationKind.RequisitionFulfilled, NotificationType.RequisitionFulfilledByDelivery, "Requisition fulfilled")]
    public async Task RequisitionMilestone_NotifiesCreatorAndRecipient_Once(
        DeliveryNotificationKind kind,
        NotificationType expectedType,
        string expectedTitle)
    {
        await using var app = await DeliveryNotificationTestApp.CreateAsync();
        var notification = app.Notification(kind);

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);

        var creator = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.CreatorEmployeeId);
        Assert.Equal(app.CreatorUserId, creator.RecipientUserId);
        Assert.Equal(app.RequestingDepartmentId, creator.DepartmentId);
        Assert.Equal(expectedType, creator.Type);
        Assert.Equal(NotificationSeverity.Standard, creator.Severity);
        Assert.Equal(expectedTitle, creator.Title);
        Assert.Contains(app.DeliveryNumber, creator.Message);
        Assert.Contains(app.RequisitionNumber, creator.Message);
        Assert.Equal($"/requisitions/{app.RequisitionId}", creator.Route);

        var recipient = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.RecipientEmployeeId);
        Assert.Equal(app.RecipientUserId, recipient.RecipientUserId);
        Assert.Equal(app.RequestingDepartmentId, recipient.DepartmentId);
        Assert.Equal(expectedType, recipient.Type);
        Assert.Equal(expectedTitle, recipient.Title);
        Assert.Equal($"/requisitions/{app.RequisitionId}", recipient.Route);

        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.EligibleViewerEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ActorEmployeeId);
    }

    [Fact]
    public async Task Milestone_WhenPartiesCannotViewRequisition_NotifiesNobody()
    {
        await using var app = await DeliveryNotificationTestApp.CreateAsync(
            creatorCanRead: false,
            recipientCanRead: false,
            recipientActive: false);

        await app.Dispatcher.NotifyAsync(app.Notification(
            DeliveryNotificationKind.Dispatched));

        Assert.Empty(app.Publisher.Published);
        Assert.Empty(await app.Db.Notifications.ToListAsync());
    }

    [Fact]
    public async Task Milestone_WhenCreatorIsActor_NotifiesOnlyRecipient()
    {
        await using var app = await DeliveryNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyAsync(app.Notification(
            DeliveryNotificationKind.ReadyForDispatch,
            actorEmployeeId: app.CreatorEmployeeId));

        var sent = Assert.Single(app.Publisher.Published);
        Assert.Equal(app.RecipientEmployeeId, sent.RecipientEmployeeId);
    }

    [Fact]
    public async Task Cancelled_NotifiesPartiesAndOnlyEligibleProcessingDeliveryViewers_Once()
    {
        await using var app = await DeliveryNotificationTestApp.CreateAsync();
        var notification = app.Notification(
            DeliveryNotificationKind.Cancelled,
            detail: "Duplicate request.");

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(3, sent.Count);

        var creator = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.CreatorEmployeeId);
        Assert.Equal(NotificationType.DeliveryCancelled, creator.Type);
        Assert.Equal("Delivery cancelled", creator.Title);
        Assert.Contains(app.DeliveryNumber, creator.Message);
        Assert.Contains("Duplicate request.", creator.Message);
        Assert.Equal($"/requisitions/{app.RequisitionId}", creator.Route);
        Assert.Equal(app.RequestingDepartmentId, creator.DepartmentId);

        var recipient = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.RecipientEmployeeId);
        Assert.Equal(NotificationType.DeliveryCancelled, recipient.Type);
        Assert.Equal($"/requisitions/{app.RequisitionId}", recipient.Route);

        var viewer = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.EligibleViewerEmployeeId);
        Assert.Equal(app.EligibleViewerUserId, viewer.RecipientUserId);
        Assert.Equal(app.ProcessingDepartmentId, viewer.DepartmentId);
        Assert.Equal(NotificationType.DeliveryCancelled, viewer.Type);
        Assert.Equal(NotificationSeverity.Standard, viewer.Severity);
        Assert.Equal("Delivery cancelled", viewer.Title);
        Assert.Contains(app.DeliveryNumber, viewer.Message);
        Assert.Equal("/fulfillment/dispatch", viewer.Route);

        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ActorEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ProcessorWithoutDeliveryReadEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.OtherDepartmentDeliveryViewerEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveEmployeeViewerEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveUserViewerEmployeeId);
    }

    [Fact]
    public async Task FulfillmentRecovered_NotifiesCreatorAndOnlyEligibleProcessingDeliveryViewers_Once()
    {
        await using var app = await DeliveryNotificationTestApp.CreateAsync();
        var notification = app.Notification(
            DeliveryNotificationKind.FulfillmentRecovered);

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);

        var creator = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.CreatorEmployeeId);
        Assert.Equal(app.CreatorUserId, creator.RecipientUserId);
        Assert.Equal(app.RequestingDepartmentId, creator.DepartmentId);
        Assert.Equal(
            NotificationType.DeliveryFulfillmentRecovered,
            creator.Type);
        Assert.Equal(NotificationSeverity.Standard, creator.Severity);
        Assert.Equal("Requisition fulfillment recovered", creator.Title);
        Assert.Contains(app.RequisitionNumber, creator.Message);
        Assert.Contains(app.DeliveryNumber, creator.Message);
        Assert.Equal($"/requisitions/{app.RequisitionId}", creator.Route);

        var viewer = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.EligibleViewerEmployeeId);
        Assert.Equal(app.EligibleViewerUserId, viewer.RecipientUserId);
        Assert.Equal(app.ProcessingDepartmentId, viewer.DepartmentId);
        Assert.Equal(
            NotificationType.DeliveryFulfillmentRecovered,
            viewer.Type);
        Assert.Equal("Requisition fulfillment recovered", viewer.Title);
        Assert.Equal("/fulfillment/dispatch", viewer.Route);

        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.RecipientEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ActorEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ProcessorWithoutDeliveryReadEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.OtherDepartmentDeliveryViewerEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveEmployeeViewerEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveUserViewerEmployeeId);
    }

    [Fact]
    public async Task MissingRequisition_IsIgnored()
    {
        await using var app = await DeliveryNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyAsync(new DeliveryNotification(
            DeliveryNotificationKind.Dispatched,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "DEL-20261220-9999",
            app.ActorEmployeeId));

        Assert.Empty(app.Publisher.Published);
    }

    private sealed class FixedProcessingDepartmentDirectory(Guid? departmentId)
        : global::Delivery.Application.Contracts.IProcessingDepartmentDirectory
    {
        public Task<Guid?> GetProcessingDepartmentIdAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(departmentId);
    }

    private sealed class DeliveryNotificationTestApp : IAsyncDisposable
    {
        private readonly IdentityDbContext _identityDb;
        private readonly OrganizationDbContext _organizationDb;
        private readonly RequisitionsDbContext _requisitionsDb;

        private DeliveryNotificationTestApp(
            NotificationsDbContext notificationsDb,
            IdentityDbContext identityDb,
            OrganizationDbContext organizationDb,
            RequisitionsDbContext requisitionsDb,
            NotificationServiceTests.RecordingPublisher publisher,
            DeliveryNotificationDispatcher dispatcher,
            Guid requisitionId,
            Guid requestingDepartmentId,
            Guid processingDepartmentId,
            Guid creatorEmployeeId,
            Guid creatorUserId,
            Guid recipientEmployeeId,
            Guid recipientUserId,
            Guid eligibleViewerEmployeeId,
            Guid eligibleViewerUserId,
            Guid actorEmployeeId,
            Guid processorWithoutDeliveryReadEmployeeId,
            Guid otherDepartmentDeliveryViewerEmployeeId,
            Guid inactiveEmployeeViewerEmployeeId,
            Guid inactiveUserViewerEmployeeId)
        {
            Db = notificationsDb;
            _identityDb = identityDb;
            _organizationDb = organizationDb;
            _requisitionsDb = requisitionsDb;
            Publisher = publisher;
            Dispatcher = dispatcher;
            RequisitionId = requisitionId;
            RequestingDepartmentId = requestingDepartmentId;
            ProcessingDepartmentId = processingDepartmentId;
            CreatorEmployeeId = creatorEmployeeId;
            CreatorUserId = creatorUserId;
            RecipientEmployeeId = recipientEmployeeId;
            RecipientUserId = recipientUserId;
            EligibleViewerEmployeeId = eligibleViewerEmployeeId;
            EligibleViewerUserId = eligibleViewerUserId;
            ActorEmployeeId = actorEmployeeId;
            ProcessorWithoutDeliveryReadEmployeeId =
                processorWithoutDeliveryReadEmployeeId;
            OtherDepartmentDeliveryViewerEmployeeId =
                otherDepartmentDeliveryViewerEmployeeId;
            InactiveEmployeeViewerEmployeeId =
                inactiveEmployeeViewerEmployeeId;
            InactiveUserViewerEmployeeId = inactiveUserViewerEmployeeId;
        }

        public NotificationsDbContext Db { get; }

        public NotificationServiceTests.RecordingPublisher Publisher { get; }

        public DeliveryNotificationDispatcher Dispatcher { get; }

        public Guid RequisitionId { get; }

        public string RequisitionNumber => "CS-26-12-001";

        public string DeliveryNumber => "DEL-20261220-0001";

        public Guid RequestingDepartmentId { get; }

        public Guid ProcessingDepartmentId { get; }

        public Guid CreatorEmployeeId { get; }

        public Guid CreatorUserId { get; }

        public Guid RecipientEmployeeId { get; }

        public Guid RecipientUserId { get; }

        public Guid EligibleViewerEmployeeId { get; }

        public Guid EligibleViewerUserId { get; }

        public Guid ActorEmployeeId { get; }

        public Guid ProcessorWithoutDeliveryReadEmployeeId { get; }

        public Guid OtherDepartmentDeliveryViewerEmployeeId { get; }

        public Guid InactiveEmployeeViewerEmployeeId { get; }

        public Guid InactiveUserViewerEmployeeId { get; }

        public static async Task<DeliveryNotificationTestApp> CreateAsync(
            bool creatorCanRead = true,
            bool recipientCanRead = true,
            bool recipientActive = true)
        {
            var notificationsDb = new NotificationsDbContext(
                new DbContextOptionsBuilder<NotificationsDbContext>()
                    .UseInMemoryDatabase($"delivery-notifications-{Guid.NewGuid():N}")
                    .Options);
            var identityDb = new IdentityDbContext(
                new DbContextOptionsBuilder<IdentityDbContext>()
                    .UseInMemoryDatabase($"delivery-identity-{Guid.NewGuid():N}")
                    .Options);
            var organizationDb = new OrganizationDbContext(
                new DbContextOptionsBuilder<OrganizationDbContext>()
                    .UseInMemoryDatabase($"delivery-organization-{Guid.NewGuid():N}")
                    .Options);
            var requisitionsDb = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseInMemoryDatabase($"delivery-requisitions-{Guid.NewGuid():N}")
                    .Options);

            var requisitionRead = new Permission { Code = "requisitions.read" };
            var deliveriesRead = new Permission { Code = "deliveries.read" };
            var requisitionReaderRole = new Role { Name = "Requisition Reader" };
            var deliveryViewerRole = new Role { Name = "Delivery Viewer" };
            var noPermissionRole = new Role { Name = "No Permission" };

            identityDb.Permissions.AddRange(requisitionRead, deliveriesRead);
            identityDb.Roles.AddRange(
                requisitionReaderRole,
                deliveryViewerRole,
                noPermissionRole);
            identityDb.RolePermissions.AddRange(
                new RolePermission
                {
                    RoleId = requisitionReaderRole.Id,
                    PermissionId = requisitionRead.Id
                },
                new RolePermission
                {
                    RoleId = deliveryViewerRole.Id,
                    PermissionId = deliveriesRead.Id
                });

            var requestingDepartmentId = Guid.NewGuid();
            var processingDepartmentId = Guid.NewGuid();
            var otherDepartmentId = Guid.NewGuid();

            var creatorEmployeeId = AddEmployee(
                requestingDepartmentId,
                creatorCanRead ? requisitionReaderRole : noPermissionRole);
            var recipientEmployeeId = AddEmployee(
                requestingDepartmentId,
                recipientCanRead ? requisitionReaderRole : noPermissionRole,
                activeUser: recipientActive);
            var eligibleViewerEmployeeId = AddEmployee(
                processingDepartmentId,
                deliveryViewerRole);
            var actorEmployeeId = AddEmployee(
                processingDepartmentId,
                deliveryViewerRole);
            var processorWithoutDeliveryReadEmployeeId = AddEmployee(
                processingDepartmentId,
                requisitionReaderRole);
            var otherDepartmentDeliveryViewerEmployeeId = AddEmployee(
                otherDepartmentId,
                deliveryViewerRole);
            var inactiveEmployeeViewerEmployeeId = AddEmployee(
                processingDepartmentId,
                deliveryViewerRole,
                activeEmployee: false);
            var inactiveUserViewerEmployeeId = AddEmployee(
                processingDepartmentId,
                deliveryViewerRole,
                activeUser: false);

            await identityDb.SaveChangesAsync();
            await organizationDb.SaveChangesAsync();

            var publisher = new NotificationServiceTests.RecordingPublisher();
            var recipientDirectory = new NotificationRecipientDirectory(
                identityDb,
                organizationDb);
            var notificationService = new NotificationService(
                new NotificationRepository(notificationsDb),
                recipientDirectory,
                publisher);

            var requisition = new Requisition(
                creatorEmployeeId,
                requestingDepartmentId,
                Guid.NewGuid(),
                "Office supplies",
                recipientEmployeeId);
            requisition.AssignRequisitionNumber("CS-26-12-001");
            requisitionsDb.Requisitions.Add(requisition);
            await requisitionsDb.SaveChangesAsync();

            var dispatcher = new DeliveryNotificationDispatcher(
                notificationService,
                new RequisitionRepository(requisitionsDb),
                recipientDirectory,
                new FixedProcessingDepartmentDirectory(processingDepartmentId),
                NullLogger<DeliveryNotificationDispatcher>.Instance);

            return new DeliveryNotificationTestApp(
                notificationsDb,
                identityDb,
                organizationDb,
                requisitionsDb,
                publisher,
                dispatcher,
                requisition.Id,
                requestingDepartmentId,
                processingDepartmentId,
                creatorEmployeeId,
                FindUserId(creatorEmployeeId),
                recipientEmployeeId,
                FindUserId(recipientEmployeeId),
                eligibleViewerEmployeeId,
                FindUserId(eligibleViewerEmployeeId),
                actorEmployeeId,
                processorWithoutDeliveryReadEmployeeId,
                otherDepartmentDeliveryViewerEmployeeId,
                inactiveEmployeeViewerEmployeeId,
                inactiveUserViewerEmployeeId);

            Guid FindUserId(Guid employeeId) =>
                identityDb.Users
                    .Local
                    .Single(user => user.EmployeeId == employeeId)
                    .Id;

            Guid AddEmployee(
                Guid departmentId,
                Role role,
                bool activeEmployee = true,
                bool activeUser = true)
            {
                var number = Guid.NewGuid().ToString("N")[..12];
                var employee = new Employee(
                    number,
                    "Test",
                    "Employee",
                    departmentId);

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

        public DeliveryNotification Notification(
            DeliveryNotificationKind kind,
            Guid? actorEmployeeId = null,
            string? detail = null) =>
            new(
                kind,
                Guid.NewGuid(),
                RequisitionId,
                DeliveryNumber,
                actorEmployeeId ?? ActorEmployeeId,
                detail);

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await _identityDb.DisposeAsync();
            await _organizationDb.DisposeAsync();
            await _requisitionsDb.DisposeAsync();
        }
    }
}
