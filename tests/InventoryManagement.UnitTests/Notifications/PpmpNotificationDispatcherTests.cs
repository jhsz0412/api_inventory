using Approvals.Application.DTOs.Approvals;
using Approvals.Domain.Enums;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notifications.Application.Services;
using Notifications.Domain.Enums;
using Notifications.Infrastructure.Persistence;
using Notifications.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Notifications;

/// <summary>
/// Verifies the scope-locked PPMP notification rules: only the assigned
/// approver or the PPMP creator is notified, never a whole department, and a
/// retried transition does not create duplicate notifications.
/// </summary>
public class PpmpNotificationDispatcherTests
{
    [Fact]
    public async Task Submitted_NotifiesOnlyTheCurrentAssignedApprover()
    {
        await using var app = await PpmpNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifySubmittedAsync(
            app.Ppmp, app.Approval(stepOne: ApprovalStepStatus.Pending, stepTwo: ApprovalStepStatus.Pending), app.RequesterEmployeeId);

        var published = Assert.Single(app.Publisher.Published);

        Assert.Equal(app.FirstApproverUserId, published.RecipientUserId);
        Assert.Equal(app.FirstApproverEmployeeId, published.RecipientEmployeeId);
        Assert.Equal(NotificationType.PpmpSubmitted, published.Type);
        Assert.Equal(NotificationSeverity.Critical, published.Severity);
        Assert.Equal("PPMP submitted for approval", published.Title);
        Assert.Contains("PPMP-2026-001", published.Message);
        Assert.Equal($"/planning/ppmps/{app.Ppmp.Id}", published.Route);
        Assert.Equal(app.DepartmentId, published.DepartmentId);

        // Neither the second approver, the creator nor an unrelated employee
        // in the same department receives the submission notification.
        Assert.DoesNotContain(
            app.Publisher.Published,
            notification =>
                notification.RecipientEmployeeId == app.SecondApproverEmployeeId ||
                notification.RecipientEmployeeId == app.RequesterEmployeeId ||
                notification.RecipientEmployeeId == app.UnrelatedEmployeeId);
    }

    [Fact]
    public async Task Submitted_Retry_DoesNotCreateDuplicateNotification()
    {
        await using var app = await PpmpNotificationTestApp.CreateAsync();
        var approval = app.Approval(
            stepOne: ApprovalStepStatus.Pending,
            stepTwo: ApprovalStepStatus.Pending);

        await app.Dispatcher.NotifySubmittedAsync(
            app.Ppmp, approval, app.RequesterEmployeeId);
        await app.Dispatcher.NotifySubmittedAsync(
            app.Ppmp, approval, app.RequesterEmployeeId);

        Assert.Equal(1, await app.Db.Notifications.CountAsync());
        Assert.Single(app.Publisher.Published);
    }

    [Fact]
    public async Task StepCompleted_NotifiesTheNextAssignedApprover()
    {
        await using var app = await PpmpNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyStepCompletedAsync(
            app.Ppmp,
            app.Approval(
                stepOne: ApprovalStepStatus.Approved,
                stepTwo: ApprovalStepStatus.Pending),
            app.FirstApproverEmployeeId);

        var published = Assert.Single(app.Publisher.Published);

        Assert.Equal(app.SecondApproverUserId, published.RecipientUserId);
        Assert.Equal(NotificationType.PpmpStepCompleted, published.Type);
        Assert.Equal("PPMP approval step completed", published.Title);
        Assert.Contains("PPMP-2026-001", published.Message);
    }

    [Fact]
    public async Task FullyApproved_NotifiesThePpmpCreator()
    {
        await using var app = await PpmpNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyFullyApprovedAsync(
            app.Ppmp,
            app.Approval(
                stepOne: ApprovalStepStatus.Approved,
                stepTwo: ApprovalStepStatus.Approved,
                isCompleted: true),
            app.SecondApproverEmployeeId);

        var published = Assert.Single(app.Publisher.Published);

        Assert.Equal(app.RequesterUserId, published.RecipientUserId);
        Assert.Equal(NotificationType.PpmpFullyApproved, published.Type);
        Assert.Equal(NotificationSeverity.Standard, published.Severity);
        Assert.Equal("PPMP fully approved", published.Title);
        Assert.Contains("PPMP-2026-001", published.Message);
    }

    [Fact]
    public async Task ReturnedAndRejected_NotifyThePpmpCreator()
    {
        await using var app = await PpmpNotificationTestApp.CreateAsync();
        var approval = app.Approval(
            stepOne: ApprovalStepStatus.Rejected,
            stepTwo: ApprovalStepStatus.Pending,
            isRejected: true);

        await app.Dispatcher.NotifyRejectedAsync(
            app.Ppmp, approval, app.FirstApproverEmployeeId);

        var rejected = Assert.Single(app.Publisher.Published);
        Assert.Equal(app.RequesterUserId, rejected.RecipientUserId);
        Assert.Equal(NotificationType.PpmpRejected, rejected.Type);
        Assert.Equal("PPMP rejected", rejected.Title);

        await app.Dispatcher.NotifyReturnedForRevisionAsync(
            app.Ppmp,
            app.Approval(
                stepOne: ApprovalStepStatus.Pending,
                stepTwo: ApprovalStepStatus.Pending),
            app.FirstApproverEmployeeId);

        var returned = app.Publisher.Published.Last();
        Assert.Equal(NotificationType.PpmpReturned, returned.Type);
        Assert.Equal("PPMP returned for revision", returned.Title);
    }

    [Fact]
    public async Task CancelledApproval_SendsAuditEntriesToPendingApproversOnly()
    {
        await using var app = await PpmpNotificationTestApp.CreateAsync();
        var approval = app.Approval(
            stepOne: ApprovalStepStatus.Pending,
            stepTwo: ApprovalStepStatus.Pending);

        await app.Dispatcher.NotifyApprovalCancelledAsync(
            app.Ppmp, approval, app.RequesterEmployeeId);

        var notifications = await app.Db.Notifications.ToListAsync();

        Assert.Equal(2, notifications.Count);
        Assert.All(
            notifications,
            notification =>
            {
                Assert.Equal(NotificationSeverity.Audit, notification.Severity);
                Assert.Equal(NotificationType.PpmpCancelled, notification.Type);
                Assert.NotEqual(
                    app.RequesterEmployeeId,
                    notification.RecipientEmployeeId);
            });
        Assert.Equal(0, await app.Service.GetUnreadCountAsync(app.FirstApproverUserId));
        Assert.Equal(0, await app.Service.GetUnreadCountAsync(app.SecondApproverUserId));
    }

    [Fact]
    public async Task OtherDepartmentUser_CannotReadOrMarkTheNotification()
    {
        await using var app = await PpmpNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifySubmittedAsync(
            app.Ppmp,
            app.Approval(
                stepOne: ApprovalStepStatus.Pending,
                stepTwo: ApprovalStepStatus.Pending),
            app.RequesterEmployeeId);

        var notification = await app.Db.Notifications.SingleAsync();

        Assert.Equal(
            0,
            (await app.Service.GetHistoryAsync(
                app.OtherDepartmentUserId, 1, 20, false)).TotalCount);

        Assert.False(await app.Service.MarkAsReadAsync(
            notification.Id, app.OtherDepartmentUserId));

        Assert.Equal(1, await app.Service.GetUnreadCountAsync(app.FirstApproverUserId));
    }

    [Fact]
    public async Task MissingWorkflow_NotifiesAdministratorsOnce()
    {
        await using var app = await PpmpNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyMissingWorkflowAsync(app.DepartmentId);
        await app.Dispatcher.NotifyMissingWorkflowAsync(app.DepartmentId);

        var notification = await app.Db.Notifications.SingleAsync();
        Assert.Equal(app.AdministratorUserId, notification.RecipientUserId);
        Assert.Equal(app.AdministratorEmployeeId, notification.RecipientEmployeeId);
        Assert.Equal(
            NotificationType.PpmpApprovalWorkflowMissing,
            notification.Type);
        Assert.Equal(NotificationSeverity.Critical, notification.Severity);
        Assert.Equal("PPMP approval workflow is missing", notification.Title);
        Assert.Equal("/approvals/workflows", notification.Route);
        Assert.Equal(
            ApprovalNotificationDispatcher.SystemAdministratorRoleName,
            app.LastRequestedRole);
    }

    private sealed class PpmpNotificationTestApp : IAsyncDisposable
    {
        private PpmpNotificationTestApp(
            NotificationsDbContext db,
            NotificationAndPublisherHolder holder,
            PpmpNotificationDispatcher dispatcher,
            FakeDirectory directory,
            FakeRoleDirectory roleDirectory)
        {
            Db = db;
            Publisher = holder.Publisher;
            Service = holder.Service;
            Dispatcher = dispatcher;
            Directory = directory;
            RoleDirectory = roleDirectory;
        }

        public NotificationsDbContext Db { get; }

        public NotificationServiceTests.RecordingPublisher Publisher { get; }

        public NotificationService Service { get; }

        public PpmpNotificationDispatcher Dispatcher { get; }

        public FakeDirectory Directory { get; }

        private FakeRoleDirectory RoleDirectory { get; }

        public string? LastRequestedRole => RoleDirectory.LastRequestedRole;

        public Guid AdministratorEmployeeId { get; } = Guid.NewGuid();

        public Guid AdministratorUserId { get; } = Guid.NewGuid();

        public Guid DepartmentId { get; } = Guid.NewGuid();

        public Guid OtherDepartmentId { get; } = Guid.NewGuid();

        public Guid RequesterEmployeeId { get; } = Guid.NewGuid();

        public Guid FirstApproverEmployeeId { get; } = Guid.NewGuid();

        public Guid SecondApproverEmployeeId { get; } = Guid.NewGuid();

        public Guid UnrelatedEmployeeId { get; } = Guid.NewGuid();

        public Guid OtherDepartmentEmployeeId { get; } = Guid.NewGuid();

        public Guid RequesterUserId { get; } = Guid.NewGuid();

        public Guid FirstApproverUserId { get; } = Guid.NewGuid();

        public Guid SecondApproverUserId { get; } = Guid.NewGuid();

        public Guid OtherDepartmentUserId { get; } = Guid.NewGuid();

        public global::Planning.Application.DTOs.Ppmps.PpmpResponse Ppmp { get; private set; } = null!;

        public static async Task<PpmpNotificationTestApp> CreateAsync()
        {
            var db = new NotificationsDbContext(
                new DbContextOptionsBuilder<NotificationsDbContext>()
                    .UseInMemoryDatabase($"ppmp-notifications-{Guid.NewGuid():N}")
                    .Options);

            var directory = new FakeDirectory();
            var roleDirectory = new FakeRoleDirectory();
            var publisher = new NotificationServiceTests.RecordingPublisher();
            var service = new NotificationService(
                new NotificationRepository(db), directory, publisher);
            var dispatcher = new PpmpNotificationDispatcher(
                service,
                NullLogger<PpmpNotificationDispatcher>.Instance,
                roleDirectory);

            var app = new PpmpNotificationTestApp(
                db,
                new NotificationAndPublisherHolder(service, publisher),
                dispatcher,
                directory,
                roleDirectory);

            app.Directory.Map(app.RequesterEmployeeId, app.RequesterUserId);
            app.Directory.Map(app.FirstApproverEmployeeId, app.FirstApproverUserId);
            app.Directory.Map(app.SecondApproverEmployeeId, app.SecondApproverUserId);
            app.Directory.Map(app.OtherDepartmentEmployeeId, app.OtherDepartmentUserId);
            app.Directory.Map(app.AdministratorEmployeeId, app.AdministratorUserId);
            app.Directory.Map(app.UnrelatedEmployeeId, Guid.NewGuid());

            app.RoleDirectory.SetRole(
                ApprovalNotificationDispatcher.SystemAdministratorRoleName,
                [app.AdministratorEmployeeId]);

            app.Ppmp = new global::Planning.Application.DTOs.Ppmps.PpmpResponse(
                Guid.NewGuid(),
                Guid.NewGuid(),
                app.DepartmentId,
                app.RequesterEmployeeId,
                "PPMP-2026-001",
                null,
                "Submitted",
                0m,
                null,
                null,
                DateTime.UtcNow,
                DateTime.UtcNow,
                [],
                []);

            await Task.CompletedTask;
            return app;
        }

        public PpmpApprovalResponse Approval(
            ApprovalStepStatus stepOne,
            ApprovalStepStatus stepTwo,
            bool isCompleted = false,
            bool isRejected = false)
        {
            var isCancelled = false;

            return new PpmpApprovalResponse
            {
                Id = Guid.NewGuid(),
                PpmpId = Ppmp.Id,
                DepartmentId = DepartmentId,
                IsCompleted = isCompleted,
                IsRejected = isRejected,
                IsCancelled = isCancelled,
                StartedAtUtc = DateTime.UtcNow,
                CompletedAtUtc = isCompleted || isRejected
                    ? DateTime.UtcNow
                    : null,
                CurrentApproverEmployeeId =
                    stepOne == ApprovalStepStatus.Pending &&
                    !isCompleted && !isRejected && !isCancelled
                        ? FirstApproverEmployeeId
                        : stepTwo == ApprovalStepStatus.Pending &&
                          !isCompleted && !isRejected && !isCancelled
                            ? SecondApproverEmployeeId
                            : null,
                Steps =
                [
                    new PpmpApprovalStepResponse
                    {
                        Id = Guid.NewGuid(),
                        ApproverEmployeeId = FirstApproverEmployeeId,
                        ApproverEmployeeName = "First Approver",
                        SequenceOrder = 1,
                        Status = stepOne
                    },
                    new PpmpApprovalStepResponse
                    {
                        Id = Guid.NewGuid(),
                        ApproverEmployeeId = SecondApproverEmployeeId,
                        ApproverEmployeeName = "Second Approver",
                        SequenceOrder = 2,
                        Status = stepTwo
                    }
                ]
            };
        }

        public ValueTask DisposeAsync() => Db.DisposeAsync();

        private sealed record NotificationAndPublisherHolder(
            NotificationService Service,
            NotificationServiceTests.RecordingPublisher Publisher);
    }

    private sealed class FakeRoleDirectory
        : global::Notifications.Application.Contracts.INotificationRoleRecipientDirectory
    {
        private readonly Dictionary<string, IReadOnlyList<Guid>> _roles = [];

        public string? LastRequestedRole { get; private set; }

        public void SetRole(string roleName, IReadOnlyList<Guid> employeeIds) =>
            _roles[roleName] = employeeIds;

        public Task<IReadOnlyList<Guid>> GetActiveEmployeeIdsByRoleNameAsync(
            string roleName,
            CancellationToken cancellationToken = default)
        {
            LastRequestedRole = roleName;

            return Task.FromResult(
                _roles.TryGetValue(roleName, out var employeeIds)
                    ? employeeIds
                    : []);
        }
    }

    private sealed class FakeDirectory
        : global::Notifications.Application.Contracts.INotificationRecipientDirectory
    {
        private readonly Dictionary<Guid, Guid> _employeeUsers = [];

        public void Map(Guid employeeId, Guid userId) =>
            _employeeUsers[employeeId] = userId;

        public Task<Guid?> GetActiveUserIdByEmployeeIdAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            _employeeUsers.TryGetValue(employeeId, out var userId);

            return Task.FromResult<Guid?>(
                userId == Guid.Empty ? null : userId);
        }
    }
}
