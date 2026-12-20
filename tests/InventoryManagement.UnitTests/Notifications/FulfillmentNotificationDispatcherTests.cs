using Fulfillment.Application.Contracts;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Application.Services;
using Notifications.Domain.Enums;
using Notifications.Infrastructure.Persistence;
using Notifications.Infrastructure.Persistence.Repositories;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Requisitions.Application.Contracts;

namespace InventoryManagement.UnitTests.Notifications;

/// <summary>
/// Verifies the fulfillment notification routing rules: the requester or
/// creator is told about preparation, shortage and cancellation; a shortage or
/// cancellation also reaches the active employees of the designated processing
/// department who may read and accept fulfillment work. Other departments and
/// employees without both permissions are never notified, the actor is never
/// notified, and repeated calls do not create duplicates.
/// </summary>
public class FulfillmentNotificationDispatcherTests
{
    [Fact]
    public async Task PreparationStarted_NotifiesOnlyRequester_Once()
    {
        await using var app = await FulfillmentNotificationTestApp.CreateAsync();

        var notification = app.Notification(
            FulfillmentNotificationKind.PreparationStarted,
            actorEmployeeId: app.EligibleProcessorEmployeeId);

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = Assert.Single(app.Publisher.Published);
        Assert.Equal(app.RequesterEmployeeId, sent.RecipientEmployeeId);
        Assert.Equal(app.RequesterUserId, sent.RecipientUserId);
        Assert.Equal(app.RequestingDepartmentId, sent.DepartmentId);
        Assert.Equal(NotificationType.FulfillmentPreparationStarted, sent.Type);
        Assert.Equal(NotificationSeverity.Standard, sent.Severity);
        Assert.Equal("Fulfillment preparation started", sent.Title);
        Assert.Contains(app.RequisitionNumber, sent.Message);
        Assert.Equal($"/requisitions/{app.RequisitionId}", sent.Route);
    }

    [Fact]
    public async Task PreparationStarted_WhenActorIsRequester_IsNotNotified()
    {
        await using var app = await FulfillmentNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyAsync(app.Notification(
            FulfillmentNotificationKind.PreparationStarted,
            actorEmployeeId: app.RequesterEmployeeId));

        Assert.Empty(app.Publisher.Published);
        Assert.Equal(0, await app.Db.Notifications.CountAsync());
    }

    [Fact]
    public async Task StockShortage_NotifiesRequesterAndOnlyEligibleProcessingEmployees()
    {
        await using var app = await FulfillmentNotificationTestApp.CreateAsync();

        var notification = app.Notification(
            FulfillmentNotificationKind.StockShortage,
            actorEmployeeId: app.ActorProcessorEmployeeId,
            detail: "Only 2 PCS are available at storage location A-01.");

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);

        var requester = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.RequesterEmployeeId);
        Assert.Equal(app.RequesterUserId, requester.RecipientUserId);
        Assert.Equal(app.RequestingDepartmentId, requester.DepartmentId);
        Assert.Equal(NotificationType.FulfillmentStockShortage, requester.Type);
        Assert.Equal(NotificationSeverity.Standard, requester.Severity);
        Assert.Equal("Insufficient stock for your requisition", requester.Title);
        Assert.Contains("Only 2 PCS", requester.Message);
        Assert.Equal($"/requisitions/{app.RequisitionId}", requester.Route);

        var processor = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.EligibleProcessorEmployeeId);
        Assert.Equal(app.EligibleProcessorUserId, processor.RecipientUserId);
        Assert.Equal(app.ProcessingDepartmentId, processor.DepartmentId);
        Assert.Equal(NotificationType.FulfillmentStockShortage, processor.Type);
        Assert.Equal(NotificationSeverity.Critical, processor.Severity);
        Assert.Equal("Insufficient stock for fulfillment", processor.Title);
        Assert.Contains("Only 2 PCS", processor.Message);
        Assert.Equal(
            $"/requisitions/{app.RequisitionId}/fulfillment",
            processor.Route);

        // Employees of another department, employees missing one of the two
        // required permissions, inactive employees/users and the actor are
        // never notified.
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.OtherDepartmentProcessorEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ReaderOnlyProcessorEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.AcceptorOnlyProcessorEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveEmployeeProcessorEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.InactiveUserProcessorEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ActorProcessorEmployeeId);
    }

    [Fact]
    public async Task Cancelled_NotifiesRequesterAndEligibleProcessingEmployees_Once()
    {
        await using var app = await FulfillmentNotificationTestApp.CreateAsync();

        var notification = app.Notification(
            FulfillmentNotificationKind.Cancelled,
            actorEmployeeId: app.ActorProcessorEmployeeId,
            detail: "Duplicate request.");

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);

        var requester = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.RequesterEmployeeId);
        Assert.Equal(NotificationType.FulfillmentCancelled, requester.Type);
        Assert.Equal(NotificationSeverity.Standard, requester.Severity);
        Assert.Equal("Fulfillment cancelled", requester.Title);
        Assert.Contains("Duplicate request.", requester.Message);
        Assert.Equal($"/requisitions/{app.RequisitionId}", requester.Route);

        var processor = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.EligibleProcessorEmployeeId);
        Assert.Equal(NotificationType.FulfillmentCancelled, processor.Type);
        Assert.Equal("Fulfillment cancelled", processor.Title);
        Assert.Contains("Duplicate request.", processor.Message);
        Assert.Equal(
            $"/requisitions/{app.RequisitionId}/fulfillment",
            processor.Route);

        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ActorProcessorEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.OtherDepartmentProcessorEmployeeId);
    }

    [Fact]
    public async Task IssuancePosted_IsDelegatedToRequisitionNotificationSink()
    {
        await using var app = await FulfillmentNotificationTestApp.CreateAsync();
        var issuanceId = Guid.NewGuid();

        await app.Dispatcher.NotifyAsync(app.Notification(
            FulfillmentNotificationKind.IssuancePosted,
            actorEmployeeId: app.ActorProcessorEmployeeId,
            detail: null,
            issuanceId: issuanceId,
            issuanceNumber: "ISS-202612-0001"));

        var delegated = Assert.Single(app.RequisitionSink.Notifications);
        Assert.Equal(
            RequisitionFulfillmentNotificationKind.IssuancePosted,
            delegated.Kind);
        Assert.Equal(app.RequisitionId, delegated.RequisitionId);
        Assert.Equal(issuanceId, delegated.DocumentId);
        Assert.Equal("ISS-202612-0001", delegated.DocumentNumber);
        Assert.Equal(app.ActorProcessorEmployeeId, delegated.ActorEmployeeId);
        Assert.Equal(
            app.ActorProcessorEmployeeId,
            delegated.IssuedByEmployeeId);
        Assert.Empty(app.Publisher.Published);
    }

    private sealed class FulfillmentNotificationTestApp : IAsyncDisposable
    {
        private readonly IdentityDbContext _identityDb;
        private readonly OrganizationDbContext _organizationDb;

        private FulfillmentNotificationTestApp(
            NotificationsDbContext notificationsDb,
            IdentityDbContext identityDb,
            OrganizationDbContext organizationDb,
            NotificationServiceTests.RecordingPublisher publisher,
            FulfillmentNotificationDispatcher dispatcher,
            RecordingRequisitionNotificationSink requisitionSink)
        {
            Db = notificationsDb;
            _identityDb = identityDb;
            _organizationDb = organizationDb;
            Publisher = publisher;
            Dispatcher = dispatcher;
            RequisitionSink = requisitionSink;
        }

        public NotificationsDbContext Db { get; }

        public NotificationServiceTests.RecordingPublisher Publisher { get; }

        public FulfillmentNotificationDispatcher Dispatcher { get; }

        public RecordingRequisitionNotificationSink RequisitionSink { get; }

        public Guid RequisitionId { get; } = Guid.NewGuid();

        public string RequisitionNumber => "CS-26-12-001";

        public Guid RequestingDepartmentId { get; } = Guid.NewGuid();

        public Guid ProcessingDepartmentId { get; } = Guid.NewGuid();

        public Guid OtherDepartmentId { get; } = Guid.NewGuid();

        public Guid RequesterEmployeeId { get; private set; }

        public Guid RequesterUserId { get; private set; }

        public Guid EligibleProcessorEmployeeId { get; private set; }

        public Guid EligibleProcessorUserId { get; private set; }

        public Guid ActorProcessorEmployeeId { get; private set; }

        public Guid ReaderOnlyProcessorEmployeeId { get; private set; }

        public Guid AcceptorOnlyProcessorEmployeeId { get; private set; }

        public Guid OtherDepartmentProcessorEmployeeId { get; private set; }

        public Guid InactiveEmployeeProcessorEmployeeId { get; private set; }

        public Guid InactiveUserProcessorEmployeeId { get; private set; }

        public static async Task<FulfillmentNotificationTestApp> CreateAsync()
        {
            var notificationsDb = new NotificationsDbContext(
                new DbContextOptionsBuilder<NotificationsDbContext>()
                    .UseInMemoryDatabase($"fulfillment-notifications-{Guid.NewGuid():N}")
                    .Options);

            var identityDb = new IdentityDbContext(
                new DbContextOptionsBuilder<IdentityDbContext>()
                    .UseInMemoryDatabase($"fulfillment-identity-{Guid.NewGuid():N}")
                    .Options);

            var organizationDb = new OrganizationDbContext(
                new DbContextOptionsBuilder<OrganizationDbContext>()
                    .UseInMemoryDatabase($"fulfillment-organization-{Guid.NewGuid():N}")
                    .Options);

            var read = new Permission { Code = "fulfillment.read" };
            var accept = new Permission { Code = "fulfillment.accept" };
            var processorRole = new Role { Name = "Processor" };
            var readerRole = new Role { Name = "Reader" };
            var acceptorRole = new Role { Name = "Acceptor" };
            var requesterRole = new Role { Name = "Requester" };

            identityDb.Permissions.AddRange(read, accept);
            identityDb.Roles.AddRange(
                processorRole,
                readerRole,
                acceptorRole,
                requesterRole);
            identityDb.RolePermissions.AddRange(
                new RolePermission
                {
                    RoleId = processorRole.Id,
                    PermissionId = read.Id
                },
                new RolePermission
                {
                    RoleId = processorRole.Id,
                    PermissionId = accept.Id
                },
                new RolePermission
                {
                    RoleId = readerRole.Id,
                    PermissionId = read.Id
                },
                new RolePermission
                {
                    RoleId = acceptorRole.Id,
                    PermissionId = accept.Id
                });

            var publisher = new NotificationServiceTests.RecordingPublisher();
            var requisitionSink = new RecordingRequisitionNotificationSink();
            var directory = new NotificationRecipientDirectory(
                identityDb,
                organizationDb);
            var service = new NotificationService(
                new NotificationRepository(notificationsDb),
                directory,
                publisher);
            var dispatcher = new FulfillmentNotificationDispatcher(
                service,
                directory,
                NullLogger<FulfillmentNotificationDispatcher>.Instance,
                requisitionSink);

            var result = new FulfillmentNotificationTestApp(
                notificationsDb,
                identityDb,
                organizationDb,
                publisher,
                dispatcher,
                requisitionSink);

            result.RequesterEmployeeId = AddEmployee(
                result.RequestingDepartmentId,
                requesterRole);
            result.RequesterUserId = FindUserId(result.RequesterEmployeeId);

            result.EligibleProcessorEmployeeId = AddEmployee(
                result.ProcessingDepartmentId,
                processorRole);
            result.EligibleProcessorUserId = FindUserId(
                result.EligibleProcessorEmployeeId);

            result.ActorProcessorEmployeeId = AddEmployee(
                result.ProcessingDepartmentId,
                processorRole);
            result.ReaderOnlyProcessorEmployeeId = AddEmployee(
                result.ProcessingDepartmentId,
                readerRole);
            result.AcceptorOnlyProcessorEmployeeId = AddEmployee(
                result.ProcessingDepartmentId,
                acceptorRole);
            result.OtherDepartmentProcessorEmployeeId = AddEmployee(
                result.OtherDepartmentId,
                processorRole);
            result.InactiveEmployeeProcessorEmployeeId = AddEmployee(
                result.ProcessingDepartmentId,
                processorRole,
                activeEmployee: false);
            result.InactiveUserProcessorEmployeeId = AddEmployee(
                result.ProcessingDepartmentId,
                processorRole,
                activeUser: false);

            await identityDb.SaveChangesAsync();
            await organizationDb.SaveChangesAsync();

            return result;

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

        public FulfillmentNotification Notification(
            FulfillmentNotificationKind kind,
            Guid actorEmployeeId,
            string? detail = null,
            Guid? issuanceId = null,
            string? issuanceNumber = null) =>
            new(
                kind,
                Guid.NewGuid(),
                RequisitionId,
                RequisitionNumber,
                RequestingDepartmentId,
                ProcessingDepartmentId,
                RequesterEmployeeId,
                actorEmployeeId,
                Guid.NewGuid(),
                detail,
                issuanceId,
                issuanceNumber);

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await _identityDb.DisposeAsync();
            await _organizationDb.DisposeAsync();
        }
    }
}
