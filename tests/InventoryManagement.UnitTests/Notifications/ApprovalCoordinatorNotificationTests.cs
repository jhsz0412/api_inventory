using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Approvals;
using Approvals.Application.DTOs.Workflows;
using Approvals.Application.Exceptions;
using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notifications.Application.Contracts;
using Notifications.Application.Services;
using Notifications.Domain.Enums;
using Notifications.Infrastructure.Persistence;
using Notifications.Infrastructure.Persistence.Repositories;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.UnitTests.Notifications;

/// <summary>
/// Verifies the Requisition approval coordinator emits notifications at the
/// workflow transition points, targets only the assigned approver or creator,
/// deduplicates retried requests, and alerts System Administrators when an
/// active workflow has no valid approver.
/// </summary>
public class ApprovalCoordinatorNotificationTests
{
    [Fact]
    public async Task SubmitAsync_Twice_NotifiesOnlyFirstApproverOnce()
    {
        await using var app = await RequisitionCoordinatorNotificationApp.CreateAsync();

        await app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId);
        await app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId);

        var notification = await app.NotificationsDb.Notifications.SingleAsync();

        Assert.Equal(app.FirstApproverUserId, notification.RecipientUserId);
        Assert.Equal(app.FirstApproverEmployeeId, notification.RecipientEmployeeId);
        Assert.Equal(NotificationType.RequisitionSubmitted, notification.Type);
        Assert.Equal($"/requisitions/{app.RequisitionId}", notification.Route);
        Assert.Single(app.Publisher.Published);

        Assert.DoesNotContain(
            app.Publisher.Published,
            item =>
                item.RecipientEmployeeId == app.SecondApproverEmployeeId ||
                item.RecipientEmployeeId == app.RequesterEmployeeId ||
                item.RecipientEmployeeId == app.UnrelatedEmployeeId ||
                item.RecipientEmployeeId == app.OtherDepartmentEmployeeId);
    }

    [Fact]
    public async Task ApproveAsync_NotifiesNextApproverThenCreatorAndDeduplicatesRetry()
    {
        await using var app = await RequisitionCoordinatorNotificationApp.CreateAsync();
        await app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId);

        await app.Coordinator.ApproveAsync(
            app.RequisitionId,
            app.FirstApproverEmployeeId,
            new ApprovalActionRequest());

        var afterFirstStep = await app.NotificationsDb.Notifications
            .OrderBy(notification => notification.CreatedAtUtc)
            .ToListAsync();
        Assert.Equal(2, afterFirstStep.Count);
        Assert.Contains(
            afterFirstStep,
            notification =>
                notification.RecipientUserId == app.SecondApproverUserId &&
                notification.Type == NotificationType.RequisitionStepCompleted);

        await app.Coordinator.ApproveAsync(
            app.RequisitionId,
            app.SecondApproverEmployeeId,
            new ApprovalActionRequest());

        // Retrying the final approval request reconciles an already completed
        // requisition but must not publish another notification.
        await app.Coordinator.ApproveAsync(
            app.RequisitionId,
            app.SecondApproverEmployeeId,
            new ApprovalActionRequest());

        var notifications = await app.NotificationsDb.Notifications
            .OrderBy(notification => notification.CreatedAtUtc)
            .ToListAsync();

        Assert.Equal(3, notifications.Count);
        var fullyApproved = Assert.Single(
            notifications,
            notification =>
                notification.Type == NotificationType.RequisitionFullyApproved);
        Assert.Equal(app.RequesterUserId, fullyApproved.RecipientUserId);
        Assert.Equal(NotificationSeverity.Standard, fullyApproved.Severity);
        Assert.Equal(3, app.Publisher.Published.Count);
    }

    [Fact]
    public async Task RejectAsync_NotifiesCreatorAndDeduplicatesRetry()
    {
        await using var app = await RequisitionCoordinatorNotificationApp.CreateAsync();
        await app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId);

        await app.Coordinator.RejectAsync(
            app.RequisitionId,
            app.FirstApproverEmployeeId,
            new ApprovalActionRequest());
        await app.Coordinator.RejectAsync(
            app.RequisitionId,
            app.FirstApproverEmployeeId,
            new ApprovalActionRequest());

        var notifications = await app.NotificationsDb.Notifications.ToListAsync();

        Assert.Equal(2, notifications.Count);
        var rejected = Assert.Single(
            notifications,
            notification =>
                notification.Type == NotificationType.RequisitionRejected);
        Assert.Equal(app.RequesterUserId, rejected.RecipientUserId);
        Assert.Equal(NotificationSeverity.Critical, rejected.Severity);
        Assert.DoesNotContain(
            notifications,
            notification =>
                notification.RecipientEmployeeId == app.UnrelatedEmployeeId ||
                notification.RecipientEmployeeId == app.OtherDepartmentEmployeeId);
    }

    [Fact]
    public async Task SubmitAsync_ActiveWorkflowWithNoValidApprover_NotifiesSystemAdministrator()
    {
        await using var app = await RequisitionCoordinatorNotificationApp.CreateAsync(
            firstApproverActive: false,
            secondApproverActive: true);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId));

        var notification = Assert.Single(
            await app.NotificationsDb.Notifications
                .Where(item =>
                    item.Type == NotificationType.ApprovalWorkflowNoValidApprover)
                .ToListAsync());

        Assert.Equal(app.AdministratorUserId, notification.RecipientUserId);
        Assert.Equal(app.AdministratorEmployeeId, notification.RecipientEmployeeId);
        Assert.Equal(NotificationSeverity.Critical, notification.Severity);
        Assert.Equal("/approvals/workflows", notification.Route);
        Assert.Contains("Requisition", notification.Message);
        Assert.Equal(
            ApprovalNotificationDispatcher.SystemAdministratorRoleName,
            app.LastRequestedRole);
    }

    [Fact]
    public async Task IntermediateApprovalAndSubmissionRetries_NotifyNextApproverOnce()
    {
        await using var app = await RequisitionCoordinatorNotificationApp.CreateAsync();
        await app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            await app.Coordinator.ApproveAsync(app.RequisitionId, app.FirstApproverEmployeeId,
                new ApprovalActionRequest());
            await app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId);
        }

        var sent = Assert.Single(app.Publisher.Published, item => item.RecipientUserId == app.SecondApproverUserId);
        Assert.Equal(NotificationType.RequisitionStepCompleted, sent.Type);
    }

    [Fact]
    public async Task ADecisionForAnOlderApprovalRound_CannotAffectTheCurrentRound()
    {
        await using var app = await RequisitionCoordinatorNotificationApp.CreateAsync();
        await app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId);
        var oldDecision = new ApprovalActionRequest
        {
            ApprovalId = Guid.NewGuid(),
            Comments = "Please update the quantities."
        };

        await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            app.Coordinator.ApproveAsync(app.RequisitionId, app.FirstApproverEmployeeId, oldDecision));
        await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            app.Coordinator.RejectAsync(app.RequisitionId, app.FirstApproverEmployeeId, oldDecision));
        await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            app.Coordinator.ReturnAsync(app.RequisitionId, app.FirstApproverEmployeeId, oldDecision));

        Assert.Equal(NotificationType.RequisitionSubmitted, Assert.Single(app.Publisher.Published).Type);
    }

    [Fact]
    public async Task ReturnAsync_OnlyNotifiesCreator_AndDeduplicatesRetry()
    {
        await using var app = await RequisitionCoordinatorNotificationApp.CreateAsync();
        await app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId);

        for (var attempt = 0; attempt < 2; attempt++)
            await app.Coordinator.ReturnAsync(app.RequisitionId, app.FirstApproverEmployeeId,
                new ApprovalActionRequest { Comments = "Please update the quantities." });

        var sent = Assert.Single(app.Publisher.Published, item => item.Type == NotificationType.RequisitionReturned);
        Assert.Equal(app.RequesterUserId, sent.RecipientUserId);
    }

    [Fact]
    public async Task CancelAsync_NotifiesCreatorAndPendingApprover_AndDeduplicatesRetry()
    {
        await using var app = await RequisitionCoordinatorNotificationApp.CreateAsync();
        await app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId);
        await app.Coordinator.ApproveAsync(app.RequisitionId, app.FirstApproverEmployeeId, new ApprovalActionRequest());

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var cancelled = await app.Coordinator.CancelAsync(app.RequisitionId, app.RequesterEmployeeId);
            Assert.Equal("Cancelled", cancelled?.Status);
        }

        var sent = app.Publisher.Published.Where(item => item.Type == NotificationType.RequisitionCancelled).ToList();
        Assert.Equal(2, sent.Count);
        Assert.Contains(sent, item => item.RecipientUserId == app.RequesterUserId && item.Severity == NotificationSeverity.Standard);
        Assert.Contains(sent, item => item.RecipientUserId == app.SecondApproverUserId && item.Severity == NotificationSeverity.Audit);
    }

    [Fact]
    public async Task MissingWorkflow_NotifiesOnlyAdministratorOnce()
    {
        await using var app = await RequisitionCoordinatorNotificationApp.CreateAsync(workflowExists: false);

        for (var attempt = 0; attempt < 2; attempt++)
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId));

        var sent = Assert.Single(app.Publisher.Published);
        Assert.Equal(app.AdministratorUserId, sent.RecipientUserId);
        Assert.Equal(NotificationType.RequisitionApprovalWorkflowMissing, sent.Type);
    }

    [Fact]
    public async Task InactiveNextApprover_NotifiesOnlyAdministratorAboutBlockedStep()
    {
        await using var app = await RequisitionCoordinatorNotificationApp.CreateAsync(secondApproverActive: false);
        await app.Coordinator.SubmitAsync(app.RequisitionId, app.RequesterEmployeeId);
        await app.Coordinator.ApproveAsync(app.RequisitionId, app.FirstApproverEmployeeId, new ApprovalActionRequest());

        Assert.DoesNotContain(app.Publisher.Published, item => item.RecipientUserId == app.SecondApproverUserId);
        var alert = Assert.Single(app.Publisher.Published, item => item.Type == NotificationType.ApprovalWorkflowNoValidApprover);
        Assert.Equal(app.AdministratorUserId, alert.RecipientUserId);
    }

    private sealed class RequisitionCoordinatorNotificationApp : IAsyncDisposable
    {
        private RequisitionCoordinatorNotificationApp(
            NotificationsDbContext notificationsDb,
            NotificationServiceTests.RecordingPublisher publisher,
            RequisitionApprovalCoordinator coordinator,
            RequisitionResponse requisition,
            IReadOnlyDictionary<Guid, Guid> employeeUsers,
            Guid firstApproverId,
            Guid secondApproverId,
            Guid unrelatedId,
            Guid otherDepartmentId,
            Guid administratorId)
        {
            NotificationsDb = notificationsDb;
            Publisher = publisher;
            Coordinator = coordinator;
            RequisitionId = requisition.Id;
            DepartmentId = requisition.DepartmentId;
            RequesterEmployeeId = requisition.RequestedByEmployeeId;
            FirstApproverEmployeeId = firstApproverId;
            SecondApproverEmployeeId = secondApproverId;
            UnrelatedEmployeeId = unrelatedId;
            OtherDepartmentEmployeeId = otherDepartmentId;
            AdministratorEmployeeId = administratorId;
            RequesterUserId = employeeUsers[RequesterEmployeeId];
            FirstApproverUserId = employeeUsers[FirstApproverEmployeeId];
            SecondApproverUserId = employeeUsers[SecondApproverEmployeeId];
            OtherDepartmentUserId = employeeUsers[OtherDepartmentEmployeeId];
            AdministratorUserId = employeeUsers[AdministratorEmployeeId];
        }

        public NotificationsDbContext NotificationsDb { get; }

        public NotificationServiceTests.RecordingPublisher Publisher { get; }

        public RequisitionApprovalCoordinator Coordinator { get; }

        public Guid RequisitionId { get; }

        public Guid DepartmentId { get; }

        public Guid RequesterEmployeeId { get; }

        public Guid FirstApproverEmployeeId { get; }

        public Guid SecondApproverEmployeeId { get; }

        public Guid UnrelatedEmployeeId { get; }

        public Guid OtherDepartmentEmployeeId { get; }

        public Guid AdministratorEmployeeId { get; }

        public Guid RequesterUserId { get; }

        public Guid FirstApproverUserId { get; }

        public Guid SecondApproverUserId { get; }

        public Guid OtherDepartmentUserId { get; }

        public Guid AdministratorUserId { get; }

        public string? LastRequestedRole { get; private set; }

        public static async Task<RequisitionCoordinatorNotificationApp> CreateAsync(
            bool firstApproverActive = true,
            bool secondApproverActive = true,
            bool workflowExists = true)
        {
            var notificationsDb = new NotificationsDbContext(
                new DbContextOptionsBuilder<NotificationsDbContext>()
                    .UseInMemoryDatabase($"requisition-coordinator-notifications-{Guid.NewGuid():N}")
                    .Options);

            var requesterId = Guid.NewGuid();
            var firstApproverId = Guid.NewGuid();
            var secondApproverId = Guid.NewGuid();
            var unrelatedId = Guid.NewGuid();
            var otherDepartmentId = Guid.NewGuid();
            var administratorId = Guid.NewGuid();
            var departmentId = Guid.NewGuid();

            var employeeUsers = new Dictionary<Guid, Guid>
            {
                [requesterId] = Guid.NewGuid(),
                [firstApproverId] = Guid.NewGuid(),
                [secondApproverId] = Guid.NewGuid(),
                [unrelatedId] = Guid.NewGuid(),
                [otherDepartmentId] = Guid.NewGuid(),
                [administratorId] = Guid.NewGuid()
            };

            var directory = new FakeDirectory(employeeUsers);
            var roleDirectory = new FakeRoleDirectory();
            var organizationDirectory = new FakeOrganizationDirectory()
                .AddEmployee(requesterId)
                .AddEmployee(firstApproverId, firstApproverActive)
                .AddEmployee(secondApproverId, secondApproverActive)
                .AddEmployee(administratorId);

            roleDirectory.SetRole(
                ApprovalNotificationDispatcher.SystemAdministratorRoleName,
                [administratorId]);

            var publisher = new NotificationServiceTests.RecordingPublisher();
            var notificationService = new NotificationService(
                new NotificationRepository(notificationsDb),
                directory,
                publisher);

            var dispatcher = new RequisitionNotificationDispatcher(
                notificationService,
                NullLogger<RequisitionNotificationDispatcher>.Instance,
                roleDirectory,
                organizationDirectory);

            var requisition = new RequisitionResponse(
                Guid.NewGuid(),
                "REQ-2026-001",
                requesterId,
                departmentId,
                Guid.NewGuid(),
                DateTime.UtcNow,
                "Office supplies",
                "Draft",
                []);

            var requisitionService = new StatefulRequisitionService(requisition);
            var approvalService = new StatefulRequisitionApprovalService(
                requisition.Id,
                departmentId,
                firstApproverId,
                secondApproverId);
            var workflowService = new FakeWorkflowService(
                departmentId, firstApproverId, secondApproverId, workflowExists);

            var coordinator = new RequisitionApprovalCoordinator(
                requisitionService,
                approvalService,
                workflowService,
                dispatcher);

            var app = new RequisitionCoordinatorNotificationApp(
                notificationsDb,
                publisher,
                coordinator,
                requisition,
                employeeUsers,
                firstApproverId,
                secondApproverId,
                unrelatedId,
                otherDepartmentId,
                administratorId);

            // Expose the recorded role lookup to the test through the directory.
            roleDirectory.OnRequested += role => app.LastRequestedRole = role;

            await Task.CompletedTask;
            return app;
        }

        public ValueTask DisposeAsync() => NotificationsDb.DisposeAsync();

        private sealed class FakeDirectory(
            IReadOnlyDictionary<Guid, Guid> employeeUsers)
            : INotificationRecipientDirectory
        {
            public Task<Guid?> GetActiveUserIdByEmployeeIdAsync(
                Guid employeeId,
                CancellationToken cancellationToken = default) =>
                Task.FromResult(
                    employeeUsers.TryGetValue(employeeId, out var userId)
                        ? userId
                        : (Guid?)null);
        }

        private sealed class FakeRoleDirectory
            : INotificationRoleRecipientDirectory
        {
            private readonly Dictionary<string, IReadOnlyList<Guid>> _roles = [];

            public event Action<string>? OnRequested;

            public void SetRole(string roleName, IReadOnlyList<Guid> employeeIds) =>
                _roles[roleName] = employeeIds;

            public Task<IReadOnlyList<Guid>> GetActiveEmployeeIdsByRoleNameAsync(
                string roleName,
                CancellationToken cancellationToken = default)
            {
                OnRequested?.Invoke(roleName);

                return Task.FromResult(
                    _roles.TryGetValue(roleName, out var employeeIds)
                        ? employeeIds
                        : []);
            }
        }

        private sealed class FakeOrganizationDirectory
            : IApprovalOrganizationDirectory
        {
            private readonly Dictionary<Guid, ApprovalEmployeeInfo> _employees = [];

            public FakeOrganizationDirectory AddEmployee(
                Guid id,
                bool isActive = true)
            {
                _employees[id] = new ApprovalEmployeeInfo(
                    id,
                    "EMP-0001",
                    "Test",
                    null,
                    "Employee",
                    isActive);

                return this;
            }

            public Task<ApprovalEmployeeInfo?> GetEmployeeAsync(
                Guid employeeId,
                CancellationToken cancellationToken = default) =>
                Task.FromResult(
                    _employees.TryGetValue(employeeId, out var employee)
                        ? employee
                        : null);

            public Task<IReadOnlyDictionary<Guid, ApprovalEmployeeInfo>>
                GetEmployeesAsync(
                    IReadOnlyCollection<Guid> employeeIds,
                    CancellationToken cancellationToken = default)
            {
                IReadOnlyDictionary<Guid, ApprovalEmployeeInfo> found =
                    employeeIds
                        .Where(_employees.ContainsKey)
                        .Distinct()
                        .ToDictionary(id => id, id => _employees[id]);

                return Task.FromResult(found);
            }

            public Task<ApprovalDepartmentInfo?> GetDepartmentAsync(
                Guid departmentId,
                CancellationToken cancellationToken = default) =>
                Task.FromResult<ApprovalDepartmentInfo?>(null);

            public Task<IReadOnlyList<ApprovalDepartmentInfo>> GetDepartmentsAsync(
                CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<ApprovalDepartmentInfo>>([]);

            public Task<IReadOnlyList<ApprovalEmployeeInfo>>
                GetActiveApproversAsync(
                    Guid? departmentId,
                    CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<ApprovalEmployeeInfo>>(
                    _employees.Values.Where(employee => employee.IsActive).ToArray());
        }

        private sealed class StatefulRequisitionService(
            RequisitionResponse requisition) : IRequisitionService
        {
            private RequisitionResponse _requisition = requisition;

            public Task<RequisitionResponse?> GetByIdAsync(
                Guid id,
                CancellationToken cancellationToken = default) =>
                Task.FromResult<RequisitionResponse?>(
                    id == _requisition.Id ? _requisition : null);

            public Task<RequisitionResponse?> GetByIdForIntegrationAsync(
                Guid id,
                CancellationToken cancellationToken = default) =>
                Task.FromResult<RequisitionResponse?>(
                    id == _requisition.Id ? _requisition : null);

            public Task<bool> IsWritableByCurrentUserAsync(
                Guid requisitionId,
                CancellationToken cancellationToken = default) =>
                Task.FromResult(requisitionId == _requisition.Id);

            public Task<RequisitionResponse?> SubmitAsync(
                Guid requisitionId,
                CancellationToken cancellationToken = default)
            {
                if (requisitionId != _requisition.Id)
                    return Task.FromResult<RequisitionResponse?>(null);

                _requisition = _requisition with { Status = "Submitted" };

                return Task.FromResult<RequisitionResponse?>(_requisition);
            }

            public Task<RequisitionResponse?> ApproveAsync(
                Guid requisitionId,
                CancellationToken cancellationToken = default)
            {
                if (requisitionId != _requisition.Id)
                    return Task.FromResult<RequisitionResponse?>(null);

                _requisition = _requisition with { Status = "Approved" };

                return Task.FromResult<RequisitionResponse?>(_requisition);
            }

            public Task<RequisitionResponse?> RejectAsync(
                Guid requisitionId,
                CancellationToken cancellationToken = default)
            {
                if (requisitionId != _requisition.Id)
                    return Task.FromResult<RequisitionResponse?>(null);

                _requisition = _requisition with { Status = "Rejected" };

                return Task.FromResult<RequisitionResponse?>(_requisition);
            }

            public Task<RequisitionResponse> CreateAsync(
                CreateRequisitionRequest request,
                Guid requestedByEmployeeId,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<RequisitionResponse?> ChangeReceivedByAsync(
                Guid requisitionId,
                UpdateRequisitionReceivedByRequest request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<IReadOnlyCollection<RequisitionResponse>> GetAllAsync(
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<IReadOnlyCollection<RequisitionResponse>>
                GetAllForIntegrationAsync(
                    CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<RequisitionResponse?> AddItemAsync(
                Guid requisitionId,
                AddRequisitionItemRequest request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<RequisitionResponse?> AddItemsAsync(
                Guid requisitionId,
                AddRequisitionItemsRequest request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<RequisitionResponse?> UpdateItemAsync(
                Guid requisitionId,
                Guid requisitionItemId,
                UpdateRequisitionItemRequest request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<RequisitionResponse?> RemoveItemAsync(
                Guid requisitionId,
                Guid requisitionItemId,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<RequisitionResponse?> ReturnForRevisionAsync(
                Guid requisitionId, CancellationToken cancellationToken = default)
            {
                _requisition = _requisition with { Status = "Returned" };
                return Task.FromResult<RequisitionResponse?>(_requisition);
            }

            public Task<RequisitionResponse?> CancelAsync(
                Guid requisitionId, CancellationToken cancellationToken = default)
            {
                _requisition = _requisition with { Status = "Cancelled" };
                return Task.FromResult<RequisitionResponse?>(_requisition);
            }

            public Task<RequisitionResponse?> FulfillAsync(
                Guid requisitionId,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<RequisitionResponse?> MarkFulfilledAfterDeliveryAsync(
                Guid requisitionId,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();
        }

        private sealed class StatefulRequisitionApprovalService(
            Guid requisitionId,
            Guid departmentId,
            Guid firstApproverId,
            Guid secondApproverId) : IRequisitionApprovalService
        {
            private readonly Guid _approvalId = Guid.NewGuid();
            private readonly DateTime _startedAtUtc = DateTime.UtcNow;
            private ApprovalStepStatus _firstStep = ApprovalStepStatus.Pending;
            private ApprovalStepStatus _secondStep = ApprovalStepStatus.Pending;
            private bool _isCompleted;
            private bool _isRejected;
            private bool _isCancelled;

            public Task<RequisitionApprovalResponse> StartAsync(
                Guid requestedRequisitionId,
                Guid requestedDepartmentId,
                Guid actorEmployeeId,
                CancellationToken cancellationToken = default)
            {
                Assert.Equal(requisitionId, requestedRequisitionId);
                Assert.Equal(departmentId, requestedDepartmentId);

                return Task.FromResult(Build());
            }

            public Task<RequisitionApprovalResponse?> GetByRequisitionIdAsync(
                Guid requestedRequisitionId,
                CancellationToken cancellationToken = default) =>
                Task.FromResult<RequisitionApprovalResponse?>(
                    requestedRequisitionId == requisitionId ? Build() : null);

            public Task<RequisitionApprovalResponse?>
                GetByRequisitionIdForIntegrationAsync(
                    Guid requestedRequisitionId,
                    CancellationToken cancellationToken = default) =>
                Task.FromResult<RequisitionApprovalResponse?>(
                    requestedRequisitionId == requisitionId ? Build() : null);

            public Task<IReadOnlyDictionary<Guid, RequisitionApprovalResponse>>
                GetByRequisitionIdsAsync(
                    IReadOnlyCollection<Guid> requisitionIds,
                    CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyDictionary<Guid, RequisitionApprovalResponse>>(
                    requisitionIds.Contains(requisitionId)
                        ? new Dictionary<Guid, RequisitionApprovalResponse>
                        {
                            [requisitionId] = Build()
                        }
                        : new Dictionary<Guid, RequisitionApprovalResponse>());

            public Task<bool> IsAssignedApproverAsync(
                Guid requestedRequisitionId,
                Guid employeeId,
                CancellationToken cancellationToken = default) =>
                Task.FromResult(
                    requestedRequisitionId == requisitionId &&
                    (employeeId == firstApproverId ||
                     employeeId == secondApproverId));

            public Task<RequisitionApprovalResponse> ApproveAsync(
                Guid requestedRequisitionId,
                Guid actorEmployeeId,
                ApprovalActionRequest request,
                CancellationToken cancellationToken = default)
            {
                Assert.Equal(requisitionId, requestedRequisitionId);

                if (_firstStep == ApprovalStepStatus.Pending &&
                    actorEmployeeId == firstApproverId)
                {
                    _firstStep = ApprovalStepStatus.Approved;
                }
                else if (_firstStep == ApprovalStepStatus.Approved &&
                         _secondStep == ApprovalStepStatus.Pending &&
                         actorEmployeeId == secondApproverId)
                {
                    _secondStep = ApprovalStepStatus.Approved;
                }
                else
                {
                    throw new InvalidOperationException(
                        "The actor is not the current pending approver.");
                }

                _isCompleted =
                    _firstStep == ApprovalStepStatus.Approved &&
                    _secondStep == ApprovalStepStatus.Approved;

                return Task.FromResult(Build());
            }

            public Task<RequisitionApprovalResponse> ReturnAsync(
                Guid requestedRequisitionId, Guid actorEmployeeId, ApprovalActionRequest request,
                CancellationToken cancellationToken = default)
            {
                Assert.Equal(firstApproverId, actorEmployeeId);
                _firstStep = ApprovalStepStatus.Returned;
                _isCancelled = true;
                return Task.FromResult(Build());
            }

            public Task<RequisitionApprovalResponse> CancelAsync(
                Guid requestedRequisitionId, Guid actorEmployeeId,
                CancellationToken cancellationToken = default)
            {
                _isCancelled = true;
                return Task.FromResult(Build());
            }

            public Task<RequisitionApprovalResponse> RejectAsync(
                Guid requestedRequisitionId,
                Guid actorEmployeeId,
                ApprovalActionRequest request,
                CancellationToken cancellationToken = default)
            {
                Assert.Equal(requisitionId, requestedRequisitionId);

                if (_firstStep == ApprovalStepStatus.Pending &&
                    actorEmployeeId == firstApproverId)
                {
                    _firstStep = ApprovalStepStatus.Rejected;
                }
                else if (_secondStep == ApprovalStepStatus.Pending &&
                         actorEmployeeId == secondApproverId)
                {
                    _secondStep = ApprovalStepStatus.Rejected;
                }
                else
                {
                    throw new InvalidOperationException(
                        "The actor is not the current pending approver.");
                }

                _isRejected = true;
                return Task.FromResult(Build());
            }

            private RequisitionApprovalResponse Build() =>
                new()
                {
                    Id = _approvalId,
                    RequisitionId = requisitionId,
                    DepartmentId = departmentId,
                    IsCompleted = _isCompleted,
                    IsRejected = _isRejected,
                    IsCancelled = _isCancelled,
                    StartedAtUtc = _startedAtUtc,
                    CompletedAtUtc = _isCompleted || _isRejected
                        ? DateTime.UtcNow
                        : null,
                    CurrentApproverEmployeeId =
                        _firstStep == ApprovalStepStatus.Pending
                            ? firstApproverId
                            : _secondStep == ApprovalStepStatus.Pending
                                ? secondApproverId
                                : null,
                    Steps =
                    [
                        new RequisitionApprovalStepResponse
                        {
                            Id = Guid.NewGuid(),
                            ApproverEmployeeId = firstApproverId,
                            ApproverEmployeeName = "First Approver",
                            SequenceOrder = 1,
                            Status = _firstStep
                        },
                        new RequisitionApprovalStepResponse
                        {
                            Id = Guid.NewGuid(),
                            ApproverEmployeeId = secondApproverId,
                            ApproverEmployeeName = "Second Approver",
                            SequenceOrder = 2,
                            Status = _secondStep
                        }
                    ]
                };
        }

        private sealed class FakeWorkflowService(
            Guid departmentId,
            Guid firstApproverId,
            Guid secondApproverId, bool workflowExists) : IApprovalWorkflowService
        {
            private readonly Guid _workflowId = Guid.NewGuid();

            public Task<IReadOnlyList<ApprovalWorkflowApproverOption>>
                GetApproverOptionsAsync(
                    CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<ApprovalWorkflowApproverOption>>([]);

            public Task<IReadOnlyList<ApprovalWorkflowDepartmentOption>>
                GetDepartmentOptionsAsync(
                    CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<ApprovalWorkflowDepartmentOption>>([]);

            public Task<ApprovalWorkflowResponse> CreateAsync(
                CreateApprovalWorkflowRequest request,
                Guid actorEmployeeId,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<ApprovalWorkflowResponse?> GetByIdAsync(
                Guid workflowId,
                CancellationToken cancellationToken = default) =>
                Task.FromResult<ApprovalWorkflowResponse?>(
                    workflowId == _workflowId ? Build() : null);

            public Task<IReadOnlyCollection<ApprovalWorkflowResponse>>
                GetByDepartmentAsync(
                    Guid requestedDepartmentId,
                    ApprovalType? approvalType = null,
                    CancellationToken cancellationToken = default) =>
                GetByDepartmentForIntegrationAsync(
                    requestedDepartmentId,
                    approvalType ?? ApprovalType.Requisition,
                    cancellationToken);

            public async Task<IReadOnlyCollection<ApprovalWorkflowResponse>>
                GetByDepartmentForIntegrationAsync(
                    Guid requestedDepartmentId,
                    ApprovalType approvalType = ApprovalType.Requisition,
                    CancellationToken cancellationToken = default)
            {
                if (!workflowExists || requestedDepartmentId != departmentId ||
                    approvalType != ApprovalType.Requisition)
                    return [];

                return await Task.FromResult<IReadOnlyCollection<ApprovalWorkflowResponse>>(
                    [Build()]);
            }

            public Task<ApprovalWorkflowResponse> UpdateAsync(
                Guid workflowId,
                UpdateApprovalWorkflowRequest request,
                Guid actorEmployeeId,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<ApprovalWorkflowResponse> SetStatusAsync(
                Guid workflowId,
                SetApprovalWorkflowStatusRequest request,
                Guid actorEmployeeId,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            private ApprovalWorkflowResponse Build() =>
                new()
                {
                    Id = _workflowId,
                    DepartmentId = departmentId,
                    ApprovalType = ApprovalType.Requisition,
                    Name = "Requisition Approval Workflow",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow,
                    Steps =
                    [
                        new ApprovalWorkflowStepResponse
                        {
                            Id = Guid.NewGuid(),
                            ApproverEmployeeId = firstApproverId,
                            ApproverEmployeeName = "First Approver",
                            SequenceOrder = 1
                        },
                        new ApprovalWorkflowStepResponse
                        {
                            Id = Guid.NewGuid(),
                            ApproverEmployeeId = secondApproverId,
                            ApproverEmployeeName = "Second Approver",
                            SequenceOrder = 2
                        }
                    ]
                };
        }
    }
}
