using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Application.Services;
using Notifications.Domain.Enums;
using Notifications.Infrastructure.Persistence;
using Notifications.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Notifications;

public class NotificationServiceTests
{
    [Fact]
    public async Task CreateAsync_PersistsNotificationBeforePublishing()
    {
        await using var app = await NotificationTestApp.CreateAsync();
        var employeeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        app.Directory.Map(employeeId, userId);

        var created = await app.Service.CreateAsync(Message(employeeId));

        Assert.NotNull(created);
        Assert.Equal("PPMP submitted for approval", created!.Title);
        Assert.Equal("Critical", created.Severity);
        Assert.Equal(1, await app.Db.Notifications.CountAsync());

        var published = Assert.Single(app.Publisher.Published);
        Assert.Equal(userId, published.RecipientUserId);
        Assert.Equal(created.Id, published.Id);
    }

    [Fact]
    public async Task CreateAsync_RetryWithSameDeduplicationKey_IsIdempotent()
    {
        await using var app = await NotificationTestApp.CreateAsync();
        var employeeId = Guid.NewGuid();
        app.Directory.Map(employeeId, Guid.NewGuid());

        var first = await app.Service.CreateAsync(Message(employeeId));
        var second = await app.Service.CreateAsync(Message(employeeId));

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(first!.Id, second!.Id);
        Assert.Equal(1, await app.Db.Notifications.CountAsync());
        Assert.Single(app.Publisher.Published);
    }

    [Fact]
    public async Task CreateAsync_EmployeeWithoutActiveUser_IsNotPersisted()
    {
        await using var app = await NotificationTestApp.CreateAsync();

        var created = await app.Service.CreateAsync(Message(Guid.NewGuid()));

        Assert.Null(created);
        Assert.Equal(0, await app.Db.Notifications.CountAsync());
        Assert.Empty(app.Publisher.Published);
    }

    [Fact]
    public async Task HistoryAndUnreadCount_AreScopedAndAuditDoesNotBadge()
    {
        await using var app = await NotificationTestApp.CreateAsync();
        var employeeA = Guid.NewGuid();
        var userA = Guid.NewGuid();
        var employeeB = Guid.NewGuid();
        var userB = Guid.NewGuid();
        app.Directory.Map(employeeA, userA);
        app.Directory.Map(employeeB, userB);

        await app.Service.CreateAsync(Message(employeeA, "standard"));
        await app.Service.CreateAsync(Message(
            employeeA,
            "audit",
            NotificationSeverity.Audit,
            "PPMP approval cancelled"));
        await app.Service.CreateAsync(Message(employeeB, "standard-b"));

        var historyA = await app.Service.GetHistoryAsync(userA, 1, 20, false);
        var historyB = await app.Service.GetHistoryAsync(userB, 1, 20, false);

        Assert.Equal(2, historyA.TotalCount);
        Assert.Equal(1, historyA.UnreadCount);
        Assert.Equal(1, await app.Service.GetUnreadCountAsync(userA));
        Assert.All(
            historyA.Items,
            item => Assert.NotEqual("standard-b", item.Title));

        Assert.Equal(1, historyB.TotalCount);
        Assert.Equal(1, historyB.UnreadCount);
    }

    [Fact]
    public async Task MarkAsReadAsync_AnotherRecipientsNotification_IsNotFound()
    {
        await using var app = await NotificationTestApp.CreateAsync();
        var employeeA = Guid.NewGuid();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        app.Directory.Map(employeeA, userA);

        var created = await app.Service.CreateAsync(Message(employeeA));

        var updated = await app.Service.MarkAsReadAsync(created!.Id, userB);

        Assert.False(updated);
        app.Db.ChangeTracker.Clear();
        var stored = await app.Db.Notifications.SingleAsync();
        Assert.False(stored.IsRead);
        Assert.Null(stored.ReadAtUtc);
        Assert.Empty(app.Publisher.ReadStateChanges);
    }

    [Fact]
    public async Task MarkAsReadAsync_PublishesOnlyWhenReadStateChanges()
    {
        await using var app = await NotificationTestApp.CreateAsync();
        var employeeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        app.Directory.Map(employeeId, userId);
        var created = await app.Service.CreateAsync(Message(employeeId));

        Assert.True(await app.Service.MarkAsReadAsync(created!.Id, userId));
        Assert.True(await app.Service.MarkAsReadAsync(created.Id, userId));

        Assert.Equal(userId, Assert.Single(app.Publisher.ReadStateChanges));
        app.Db.ChangeTracker.Clear();
        Assert.True((await app.Db.Notifications.SingleAsync()).IsRead);
    }

    [Fact]
    public async Task MarkAllAsReadAsync_OnlyUpdatesTheRecipientsNotifications()
    {
        await using var app = await NotificationTestApp.CreateAsync();
        var employeeA = Guid.NewGuid();
        var userA = Guid.NewGuid();
        var employeeB = Guid.NewGuid();
        var userB = Guid.NewGuid();
        app.Directory.Map(employeeA, userA);
        app.Directory.Map(employeeB, userB);

        await app.Service.CreateAsync(Message(employeeA, "a"));
        await app.Service.CreateAsync(Message(employeeB, "b"));

        var updated = await app.Service.MarkAllAsReadAsync(userA);

        Assert.Equal(1, updated);
        Assert.Equal(0, await app.Service.GetUnreadCountAsync(userA));
        Assert.Equal(1, await app.Service.GetUnreadCountAsync(userB));
        Assert.Equal(userA, Assert.Single(app.Publisher.ReadStateChanges));
    }

    [Fact]
    public async Task MarkAsReadByRouteAsync_MarksOnlyMatchingUnreadNotifications()
    {
        await using var app = await NotificationTestApp.CreateAsync();
        var employeeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        app.Directory.Map(employeeId, userId);

        var ppmpId = Guid.NewGuid();
        var route = $"/planning/ppmps/{ppmpId}";

        await app.Service.CreateAsync(Message(employeeId, "matching", route: route));
        await app.Service.CreateAsync(Message(
            employeeId,
            "other-route",
            route: $"/planning/ppmps/{Guid.NewGuid()}"));

        var updated = await app.Service.MarkAsReadByRouteAsync(userId, route);

        Assert.Equal(1, updated);
        Assert.Equal(1, await app.Service.GetUnreadCountAsync(userId));
        Assert.Equal(userId, Assert.Single(app.Publisher.ReadStateChanges));
    }

    private static NotificationMessage Message(
        Guid employeeId,
        string key = "ppmp-submitted",
        NotificationSeverity severity = NotificationSeverity.Critical,
        string? title = null,
        string? route = null)
    {
        return new NotificationMessage(
            employeeId,
            Guid.NewGuid(),
            NotificationType.PpmpSubmitted,
            severity,
            title ?? "PPMP submitted for approval",
            "PPMP PPMP-2026-001 was submitted and is awaiting your approval.",
            route ?? "/planning/ppmps/00000000-0000-0000-0000-000000000001",
            key);
    }

    private sealed class NotificationTestApp : IAsyncDisposable
    {
        private NotificationTestApp(
            NotificationsDbContext db,
            RecordingPublisher publisher,
            NotificationService service,
            FakeRecipientDirectory directory)
        {
            Db = db;
            Publisher = publisher;
            Service = service;
            Directory = directory;
        }

        public NotificationsDbContext Db { get; }

        public RecordingPublisher Publisher { get; }

        public NotificationService Service { get; }

        public FakeRecipientDirectory Directory { get; }

        public static Task<NotificationTestApp> CreateAsync()
        {
            var db = new NotificationsDbContext(
                new DbContextOptionsBuilder<NotificationsDbContext>()
                    .UseInMemoryDatabase($"notifications-{Guid.NewGuid():N}")
                    .Options);

            var directory = new FakeRecipientDirectory();
            var publisher = new RecordingPublisher();
            var service = new NotificationService(
                new NotificationRepository(db),
                directory,
                publisher);

            return Task.FromResult(new NotificationTestApp(
                db, publisher, service, directory));
        }

        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    internal sealed class FakeRecipientDirectory : INotificationRecipientDirectory
    {
        private readonly Dictionary<Guid, Guid> _employeeUsers = [];

        public FakeRecipientDirectory Map(Guid employeeId, Guid userId)
        {
            _employeeUsers[employeeId] = userId;
            return this;
        }

        public Task<Guid?> GetActiveUserIdByEmployeeIdAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            _employeeUsers.TryGetValue(employeeId, out var userId);

            return Task.FromResult<Guid?>(
                userId == Guid.Empty ? null : userId);
        }
    }

    internal sealed class RecordingPublisher : INotificationRealtimePublisher
    {
        public List<global::Notifications.Domain.Entities.Notification> Published { get; } = [];
        public List<Guid> ReadStateChanges { get; } = [];

        public Task PublishAsync(
            global::Notifications.Domain.Entities.Notification notification,
            CancellationToken cancellationToken = default)
        {
            Published.Add(notification);
            return Task.CompletedTask;
        }

        public Task PublishReadStateChangedAsync(
            Guid recipientUserId,
            CancellationToken cancellationToken = default)
        {
            ReadStateChanges.Add(recipientUserId);
            return Task.CompletedTask;
        }
    }
}
