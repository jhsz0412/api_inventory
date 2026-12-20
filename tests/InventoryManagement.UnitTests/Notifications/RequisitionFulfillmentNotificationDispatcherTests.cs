using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notifications.Application.DTOs;
using Notifications.Application.Services;
using Notifications.Domain.Enums;
using Notifications.Infrastructure.Persistence;
using Notifications.Infrastructure.Persistence.Repositories;
using Requisitions.Application.Contracts;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;
using Requisitions.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Notifications;

/// <summary>
/// Verifies the issuance, return and correction notification translation:
/// only the requisition creator/recipient (for issuance) and the creator plus
/// the employee responsible for the original issuance (for returns and
/// corrections) are notified, and repeated notifications are deduplicated.
/// </summary>
public class RequisitionFulfillmentNotificationDispatcherTests
{
    [Fact]
    public async Task PartiallyIssued_NotifiesCreatorAndRecipient_Once()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync(
            fulfilled: false);
        var documentId = Guid.NewGuid();

        var notification = app.Notification(
            RequisitionFulfillmentNotificationKind.PartiallyIssued,
            documentId,
            "ISS-202612-0001");

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);

        var creator = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.RequesterEmployeeId);
        Assert.Equal(app.RequesterUserId, creator.RecipientUserId);
        Assert.Equal(app.DepartmentId, creator.DepartmentId);
        Assert.Equal(NotificationType.RequisitionPartiallyIssued, creator.Type);
        Assert.Equal(NotificationSeverity.Standard, creator.Severity);
        Assert.Equal("Requisition partially issued", creator.Title);
        Assert.Contains("was partially issued", creator.Message);
        Assert.Contains("ISS-202612-0001", creator.Message);
        Assert.Equal($"/requisitions/{app.RequisitionId}", creator.Route);

        var recipient = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.RecipientEmployeeId);
        Assert.Equal(app.RecipientUserId, recipient.RecipientUserId);
        Assert.Equal(NotificationType.RequisitionPartiallyIssued, recipient.Type);
        Assert.Equal($"/requisitions/{app.RequisitionId}", recipient.Route);

        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.UnrelatedEmployeeId);
    }

    [Fact]
    public async Task FullyIssued_NotifiesCreatorAndRecipient_Once()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync(
            fulfilled: true);
        var documentId = Guid.NewGuid();

        var notification = app.Notification(
            RequisitionFulfillmentNotificationKind.FullyIssued,
            documentId,
            "ISS-202612-0002",
            isFullyFulfilled: true);

        await app.Dispatcher.NotifyAsync(notification);
        await app.Dispatcher.NotifyAsync(notification);

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);
        Assert.All(
            sent,
            item =>
            {
                Assert.Equal(NotificationType.RequisitionFullyIssued, item.Type);
                Assert.Equal("Requisition fully issued", item.Title);
                Assert.Contains("has been fully issued", item.Message);
                Assert.Contains("ISS-202612-0002", item.Message);
                Assert.Equal($"/requisitions/{app.RequisitionId}", item.Route);
            });
        Assert.Contains(
            sent,
            item => item.RecipientEmployeeId == app.RequesterEmployeeId);
        Assert.Contains(
            sent,
            item => item.RecipientEmployeeId == app.RecipientEmployeeId);
    }

    [Theory]
    [InlineData(false, NotificationType.RequisitionPartiallyIssued)]
    [InlineData(true, NotificationType.RequisitionFullyIssued)]
    public async Task IssuancePosted_UsesCommittedRequisitionStatus(
        bool fulfilled,
        NotificationType expectedType)
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync(
            fulfilled: fulfilled);

        await app.Dispatcher.NotifyAsync(app.Notification(
            RequisitionFulfillmentNotificationKind.IssuancePosted,
            Guid.NewGuid(),
            "ISS-202612-0003",
            actorEmployeeId: app.ActorEmployeeId));

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);
        Assert.All(sent, item => Assert.Equal(expectedType, item.Type));
        Assert.Contains(
            sent,
            item => item.RecipientEmployeeId == app.RequesterEmployeeId);
        Assert.Contains(
            sent,
            item => item.RecipientEmployeeId == app.RecipientEmployeeId);
    }

    [Fact]
    public async Task ActorIsNeverNotified()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync(
            fulfilled: false);

        await app.Dispatcher.NotifyAsync(app.Notification(
            RequisitionFulfillmentNotificationKind.PartiallyIssued,
            Guid.NewGuid(),
            "ISS-202612-0004",
            actorEmployeeId: app.RequesterEmployeeId));

        var sent = Assert.Single(app.Publisher.Published);
        Assert.Equal(app.RecipientEmployeeId, sent.RecipientEmployeeId);
    }

    [Fact]
    public async Task Return_NotifiesCreatorAndOriginalIssuer_NotRecipient()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync(
            fulfilled: true);

        await app.Dispatcher.NotifyAsync(app.Notification(
            RequisitionFulfillmentNotificationKind.IssuanceReturned,
            Guid.NewGuid(),
            "RTR-202612-0001",
            actorEmployeeId: app.ActorEmployeeId,
            issuedByEmployeeId: app.IssuerEmployeeId,
            sourceDocumentNumber: "ISS-202612-0001"));

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);

        var creator = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.RequesterEmployeeId);
        Assert.Equal(NotificationType.RequisitionIssuanceReturned, creator.Type);
        Assert.Equal(NotificationSeverity.Standard, creator.Severity);
        Assert.Equal("Issuance returned", creator.Title);
        Assert.Contains("ISS-202612-0001", creator.Message);
        Assert.Contains("RTR-202612-0001", creator.Message);
        Assert.Equal($"/requisitions/{app.RequisitionId}", creator.Route);

        var issuer = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.IssuerEmployeeId);
        Assert.Equal(app.IssuerUserId, issuer.RecipientUserId);
        Assert.Equal(NotificationType.RequisitionIssuanceReturned, issuer.Type);

        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.RecipientEmployeeId);
        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.ActorEmployeeId);
    }

    [Fact]
    public async Task Correction_NotifiesCreatorAndOriginalIssuer_NotRecipient()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync(
            fulfilled: true);

        await app.Dispatcher.NotifyAsync(app.Notification(
            RequisitionFulfillmentNotificationKind.IssuanceCorrected,
            Guid.NewGuid(),
            "COR-202612-0001",
            actorEmployeeId: app.ActorEmployeeId,
            issuedByEmployeeId: app.IssuerEmployeeId,
            sourceDocumentNumber: "ISS-202612-0001"));

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);

        var creator = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.RequesterEmployeeId);
        Assert.Equal(NotificationType.RequisitionIssuanceCorrected, creator.Type);
        Assert.Equal(NotificationSeverity.Standard, creator.Severity);
        Assert.Equal("Issuance corrected", creator.Title);
        Assert.Contains("ISS-202612-0001", creator.Message);
        Assert.Contains("COR-202612-0001", creator.Message);
        Assert.Equal($"/requisitions/{app.RequisitionId}", creator.Route);

        var issuer = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.IssuerEmployeeId);
        Assert.Equal(app.IssuerUserId, issuer.RecipientUserId);
        Assert.Equal(NotificationType.RequisitionIssuanceCorrected, issuer.Type);

        Assert.DoesNotContain(
            sent,
            item => item.RecipientEmployeeId == app.RecipientEmployeeId);
    }

    [Fact]
    public async Task MissingRequisition_IsIgnored()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync(
            fulfilled: false);

        await app.Dispatcher.NotifyAsync(new RequisitionFulfillmentNotification(
            RequisitionFulfillmentNotificationKind.PartiallyIssued,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ISS-202612-0005",
            app.ActorEmployeeId));

        Assert.Empty(app.Publisher.Published);
    }

    private sealed class RequisitionNotificationTestApp : IAsyncDisposable
    {
        private readonly RequisitionsDbContext _requisitionsDb;

        private RequisitionNotificationTestApp(
            NotificationsDbContext db,
            RequisitionsDbContext requisitionsDb,
            NotificationServiceTests.RecordingPublisher publisher,
            RequisitionFulfillmentNotificationDispatcher dispatcher,
            Requisition requisition,
            Guid requesterEmployeeId,
            Guid requesterUserId,
            Guid recipientEmployeeId,
            Guid recipientUserId,
            Guid issuerEmployeeId,
            Guid issuerUserId,
            Guid actorEmployeeId,
            Guid unrelatedEmployeeId)
        {
            Db = db;
            _requisitionsDb = requisitionsDb;
            Publisher = publisher;
            Dispatcher = dispatcher;
            Requisition = requisition;
            RequesterEmployeeId = requesterEmployeeId;
            RequesterUserId = requesterUserId;
            RecipientEmployeeId = recipientEmployeeId;
            RecipientUserId = recipientUserId;
            IssuerEmployeeId = issuerEmployeeId;
            IssuerUserId = issuerUserId;
            ActorEmployeeId = actorEmployeeId;
            UnrelatedEmployeeId = unrelatedEmployeeId;
        }

        public NotificationsDbContext Db { get; }

        public NotificationServiceTests.RecordingPublisher Publisher { get; }

        public RequisitionFulfillmentNotificationDispatcher Dispatcher { get; }

        public Requisition Requisition { get; }

        public Guid RequisitionId => Requisition.Id;

        public Guid DepartmentId => Requisition.DepartmentId;

        public Guid RequesterEmployeeId { get; }

        public Guid RequesterUserId { get; }

        public Guid RecipientEmployeeId { get; }

        public Guid RecipientUserId { get; }

        public Guid IssuerEmployeeId { get; }

        public Guid IssuerUserId { get; }

        public Guid ActorEmployeeId { get; }

        public Guid UnrelatedEmployeeId { get; }

        public static async Task<RequisitionNotificationTestApp> CreateAsync(
            bool fulfilled)
        {
            var notificationsDb = new NotificationsDbContext(
                new DbContextOptionsBuilder<NotificationsDbContext>()
                    .UseInMemoryDatabase($"issuance-notifications-{Guid.NewGuid():N}")
                    .Options);

            var requisitionsDb = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseInMemoryDatabase($"issuance-requisitions-{Guid.NewGuid():N}")
                    .Options);

            var departmentId = Guid.NewGuid();
            var requesterEmployeeId = Guid.NewGuid();
            var recipientEmployeeId = Guid.NewGuid();
            var issuerEmployeeId = Guid.NewGuid();
            var actorEmployeeId = Guid.NewGuid();
            var unrelatedEmployeeId = Guid.NewGuid();

            var requesterUserId = Guid.NewGuid();
            var recipientUserId = Guid.NewGuid();
            var issuerUserId = Guid.NewGuid();
            var actorUserId = Guid.NewGuid();
            var unrelatedUserId = Guid.NewGuid();

            var directory = new NotificationServiceTests.FakeRecipientDirectory()
                .Map(requesterEmployeeId, requesterUserId)
                .Map(recipientEmployeeId, recipientUserId)
                .Map(issuerEmployeeId, issuerUserId)
                .Map(actorEmployeeId, actorUserId)
                .Map(unrelatedEmployeeId, unrelatedUserId);

            var publisher = new NotificationServiceTests.RecordingPublisher();
            var service = new NotificationService(
                new NotificationRepository(notificationsDb),
                directory,
                publisher);

            var requisition = new Requisition(
                requesterEmployeeId,
                departmentId,
                Guid.NewGuid(),
                "Office supplies",
                recipientEmployeeId);

            requisition.AssignRequisitionNumber("CS-26-12-001");
            requisition.AddItem(new RequisitionItem(
                requisition.Id,
                Guid.NewGuid(),
                Guid.NewGuid(),
                10m,
                5m));
            requisition.Submit();
            requisition.Approve();
            requisition.BeginFulfillment();

            if (fulfilled)
                requisition.MarkFulfilled();

            requisitionsDb.Requisitions.Add(requisition);
            await requisitionsDb.SaveChangesAsync();

            var dispatcher = new RequisitionFulfillmentNotificationDispatcher(
                service,
                new RequisitionRepository(requisitionsDb),
                NullLogger<RequisitionFulfillmentNotificationDispatcher>.Instance);

            return new RequisitionNotificationTestApp(
                notificationsDb,
                requisitionsDb,
                publisher,
                dispatcher,
                requisition,
                requesterEmployeeId,
                requesterUserId,
                recipientEmployeeId,
                recipientUserId,
                issuerEmployeeId,
                issuerUserId,
                actorEmployeeId,
                unrelatedEmployeeId);
        }

        public RequisitionFulfillmentNotification Notification(
            RequisitionFulfillmentNotificationKind kind,
            Guid documentId,
            string documentNumber,
            Guid? actorEmployeeId = null,
            Guid? issuedByEmployeeId = null,
            string? sourceDocumentNumber = null,
            bool isFullyFulfilled = false) =>
            new(
                kind,
                RequisitionId,
                documentId,
                documentNumber,
                actorEmployeeId ?? ActorEmployeeId,
                isFullyFulfilled,
                issuedByEmployeeId,
                sourceDocumentNumber);

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await _requisitionsDb.DisposeAsync();
        }
    }
}
