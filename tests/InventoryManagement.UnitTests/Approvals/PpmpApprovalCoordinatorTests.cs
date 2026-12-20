using Approvals.Application.Contracts;
using Approvals.Application.Services;
using Approvals.Domain.Enums;
using Approvals.Infrastructure.Persistence;
using Approvals.Infrastructure.Persistence.Repositories;
using BuildingBlocks.Application.Security;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notifications.Application.Contracts;
using Notifications.Application.Services;
using Notifications.Domain.Enums;
using Notifications.Infrastructure.Persistence;
using Notifications.Infrastructure.Persistence.Repositories;
using Planning.Application.Contracts;
using InventoryManagement.UnitTests.Notifications;
using InventoryManagement.UnitTests.Planning;
using Planning.Application.DTOs.Ppmps;
using Planning.Application.Services.Ppmps;
using Planning.Domain.Entities;
using Planning.Infrastructure.Persistence;
using Planning.Infrastructure.Repositories;

namespace InventoryManagement.UnitTests.Approvals;

/// <summary>
/// The PPMP coordinator is the only path that moves a PPMP through approval, so
/// the PPMP status and the approval process cannot drift apart.
/// </summary>
public class PpmpApprovalCoordinatorTests
{
    [Fact]
    public async Task SubmitAsync_StartsApprovalChainAndKeepsPpmpSubmitted()
    {
        await using var app = await PpmpCoordinatorTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();

        var submitted = await app.Coordinator.SubmitAsync(
            ppmp.Id, app.RequesterId);

        Assert.NotNull(submitted);
        Assert.Equal("Submitted", submitted!.Status);

        var approval = await app.ApprovalService.GetByPpmpIdForIntegrationAsync(
            ppmp.Id);

        Assert.NotNull(approval);
        Assert.False(approval!.IsCompleted);
        Assert.Equal(app.FirstApproverId, approval.CurrentApproverEmployeeId);
    }

    [Fact]
    public async Task SubmitAsync_Twice_DoesNotCreateSecondApproval()
    {
        await using var app = await PpmpCoordinatorTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();

        await app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId);
        await app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId);

        Assert.Equal(1, app.ApprovalsDb.PpmpApprovals.Count());
    }

    [Fact]
    public async Task SubmitAsync_Twice_DoesNotCreateDuplicateNotification()
    {
        await using var app = await PpmpCoordinatorTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();

        await app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId);
        await app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId);

        Assert.Equal(1, await app.NotificationsDb.Notifications.CountAsync());
        Assert.Single(app.Publisher.Published);
    }

    [Fact]
    public async Task SubmitAsync_ActiveWorkflowWithNoValidApprover_NotifiesSystemAdministrator()
    {
        await using var app = await PpmpCoordinatorTestApp.CreateAsync();
        app.Directory.Employees[app.FirstApproverId] =
            app.Directory.Employees[app.FirstApproverId] with { IsActive = false };
        app.Directory.Employees[app.SecondApproverId] =
            app.Directory.Employees[app.SecondApproverId] with { IsActive = false };
        var ppmp = await app.CreateDraftPpmpAsync();

        await app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId);

        var adminNotifications = await app.NotificationsDb.Notifications
            .Where(notification =>
                notification.Type == NotificationType.ApprovalWorkflowNoValidApprover)
            .ToListAsync();
        var notification = Assert.Single(adminNotifications);

        Assert.Equal(app.AdministratorUserId, notification.RecipientUserId);
        Assert.Equal(app.AdministratorEmployeeId, notification.RecipientEmployeeId);
        Assert.Equal(NotificationSeverity.Critical, notification.Severity);
        Assert.Equal("/approvals/workflows", notification.Route);
        Assert.Contains("PPMP", notification.Message);
    }

    [Fact]
    public async Task SubmitAsync_NoActivePpmpWorkflow_ThrowsAndLeavesDraft()
    {
        await using var app = await PpmpCoordinatorTestApp.CreateAsync(
            configurePpmpWorkflow: false);
        var ppmp = await app.CreateDraftPpmpAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId));

        app.PlanningDb.ChangeTracker.Clear();

        var reloaded = await app.PpmpService.GetByIdAsync(ppmp.Id);
        Assert.Equal("Draft", reloaded!.Status);
    }

    [Fact]
    public async Task ApproveAsync_IntermediateStep_DoesNotApprovePpmp()
    {
        await using var app = await PpmpCoordinatorTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();
        await app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId);

        var intermediate = await app.Coordinator.ApproveAsync(
            ppmp.Id, app.FirstApproverId, "First step ok");

        Assert.NotNull(intermediate);
        Assert.Equal("Submitted", intermediate!.Status);

        app.PlanningDb.ChangeTracker.Clear();
        var reloaded = await app.PpmpService.GetByIdAsync(ppmp.Id);
        Assert.Equal("Submitted", reloaded!.Status);
    }

    [Fact]
    public async Task ApproveAsync_FinalStep_ApprovesPpmp()
    {
        await using var app = await PpmpCoordinatorTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();
        await app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId);

        await app.Coordinator.ApproveAsync(ppmp.Id, app.FirstApproverId);

        var approved = await app.Coordinator.ApproveAsync(
            ppmp.Id, app.SecondApproverId, "Final approval");

        Assert.NotNull(approved);
        Assert.Equal("Approved", approved!.Status);
        Assert.NotNull(approved.ApprovedAtUtc);
    }

    [Fact]
    public async Task ApproveAsync_Requester_IsRejectedEvenWhenAssigned()
    {
        await using var app = await PpmpCoordinatorTestApp.CreateAsync(
            requesterIsFirstApprover: true);
        var ppmp = await app.CreateDraftPpmpAsync();
        await app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            app.Coordinator.ApproveAsync(ppmp.Id, app.RequesterId));
    }

    [Fact]
    public async Task RejectAsync_RejectsThePpmp()
    {
        await using var app = await PpmpCoordinatorTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();
        await app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId);

        var rejected = await app.Coordinator.RejectAsync(
            ppmp.Id, app.FirstApproverId, "Missing justification");

        Assert.NotNull(rejected);
        Assert.Equal("Rejected", rejected!.Status);
    }

    [Fact]
    public async Task ReturnForRevisionAsync_ClosesApprovalAndAllowsResubmission()
    {
        await using var app = await PpmpCoordinatorTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();
        await app.Coordinator.SubmitAsync(ppmp.Id, app.RequesterId);

        var returned = await app.Coordinator.ReturnForRevisionAsync(
            ppmp.Id, app.RequesterId, "Revise the quantities");

        Assert.NotNull(returned);
        Assert.Equal("ReturnedForRevision", returned!.Status);

        var cancelled = await app.ApprovalService
            .GetByPpmpIdForIntegrationAsync(ppmp.Id);
        Assert.True(cancelled!.IsCancelled);

        var resubmitted = await app.Coordinator.SubmitAsync(
            ppmp.Id, app.RequesterId);

        Assert.NotNull(resubmitted);
        Assert.Equal("Submitted", resubmitted!.Status);

        var restarted = await app.ApprovalService
            .GetByPpmpIdForIntegrationAsync(ppmp.Id);
        Assert.NotEqual(cancelled.Id, restarted!.Id);
        Assert.False(restarted.IsCancelled);
    }

    private sealed class PpmpCoordinatorTestApp : IAsyncDisposable
    {
        private PpmpCoordinatorTestApp(
            PlanningDbContext planningDb,
            ApprovalsDbContext approvalsDb,
            NotificationsDbContext notificationsDb,
            NotificationServiceTests.RecordingPublisher publisher,
            PpmpService ppmpService,
            PpmpApprovalService approvalService,
            PpmpApprovalCoordinator coordinator,
            FakeOrganizationDirectory directory,
            FiscalYear fiscalYear,
            Guid departmentId,
            Guid requesterId,
            Guid firstApproverId,
            Guid secondApproverId,
            Guid administratorEmployeeId,
            Guid administratorUserId,
            Guid inventoryItemId)
        {
            PlanningDb = planningDb;
            ApprovalsDb = approvalsDb;
            NotificationsDb = notificationsDb;
            Publisher = publisher;
            PpmpService = ppmpService;
            ApprovalService = approvalService;
            Coordinator = coordinator;
            Directory = directory;
            FiscalYear = fiscalYear;
            DepartmentId = departmentId;
            RequesterId = requesterId;
            FirstApproverId = firstApproverId;
            SecondApproverId = secondApproverId;
            AdministratorEmployeeId = administratorEmployeeId;
            AdministratorUserId = administratorUserId;
            InventoryItemId = inventoryItemId;
        }

        public PlanningDbContext PlanningDb { get; }

        public ApprovalsDbContext ApprovalsDb { get; }

        public NotificationsDbContext NotificationsDb { get; }

        public NotificationServiceTests.RecordingPublisher Publisher { get; }

        public PpmpService PpmpService { get; }

        public PpmpApprovalService ApprovalService { get; }

        public PpmpApprovalCoordinator Coordinator { get; }

        public FakeOrganizationDirectory Directory { get; }

        public FiscalYear FiscalYear { get; }

        public Guid DepartmentId { get; }

        public Guid RequesterId { get; }

        public Guid FirstApproverId { get; }

        public Guid SecondApproverId { get; }

        public Guid AdministratorEmployeeId { get; }

        public Guid AdministratorUserId { get; }

        public Guid InventoryItemId { get; }

        public static async Task<PpmpCoordinatorTestApp> CreateAsync(
            bool configurePpmpWorkflow = true,
            bool requesterIsFirstApprover = false)
        {
            var planningDb = new PlanningDbContext(
                new DbContextOptionsBuilder<PlanningDbContext>()
                    .UseInMemoryDatabase($"planning-{Guid.NewGuid():N}")
                    .Options);

            var approvalsDb = new ApprovalsDbContext(
                new DbContextOptionsBuilder<ApprovalsDbContext>()
                    .UseInMemoryDatabase($"approvals-{Guid.NewGuid():N}")
                    .Options);

            var fiscalYear = new FiscalYear(
                "FY-2026",
                "Fiscal Year 2026",
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 12, 31));

            planningDb.FiscalYears.Add(fiscalYear);
            await planningDb.SaveChangesAsync();

            var departmentId = Guid.NewGuid();
            var requesterId = Guid.NewGuid();
            var firstApproverId = requesterIsFirstApprover
                ? requesterId
                : Guid.NewGuid();
            var secondApproverId = Guid.NewGuid();
            var administratorEmployeeId = Guid.NewGuid();
            var administratorUserId = Guid.NewGuid();
            var inventoryItemId = Guid.NewGuid();

            var ppmpService = new PpmpService(
                new PpmpRepository(planningDb),
                new FiscalYearRepository(planningDb),
                new FakeDepartmentLookup(departmentId),
                new FakeInventoryLookup(inventoryItemId),
                new FakeEmployeeLookup(),
                new FakeUsageProvider(),
                new FakePpmpApprovalAccessProvider(),
                new FakeAccessContextProvider(new AccessContext(
                    Guid.NewGuid(),
                    requesterId,
                    departmentId,
                    [])));

            var directory = new FakeOrganizationDirectory()
                .AddDepartment(departmentId)
                .AddEmployee(requesterId)
                .AddEmployee(firstApproverId)
                .AddEmployee(secondApproverId)
                .AddEmployee(administratorEmployeeId);

            var workflowService = new ApprovalWorkflowService(
                new ApprovalsRepository(approvalsDb),
                directory,
                new FakeApprovalsAccessContextProvider(
                    ApprovalsTestAccess.Create(requesterId, departmentId)));

            var approvalService = new PpmpApprovalService(
                new ApprovalsRepository(approvalsDb),
                directory,
                new FakeApprovalsAccessContextProvider(null));

            if (configurePpmpWorkflow)
            {
                await PpmpApprovalServiceTests.SeedActiveWorkflowAsync(
                    approvalsDb,
                    departmentId,
                    ApprovalType.Ppmp,
                    firstApproverId,
                    secondApproverId);
            }

            var notificationsDb = new NotificationsDbContext(
                new DbContextOptionsBuilder<NotificationsDbContext>()
                    .UseInMemoryDatabase($"ppmp-coordinator-notifications-{Guid.NewGuid():N}")
                    .Options);

            var notificationDirectory = new FakeNotificationRecipientDirectory();
            notificationDirectory.Map(requesterId, Guid.NewGuid());
            notificationDirectory.Map(firstApproverId, Guid.NewGuid());
            notificationDirectory.Map(secondApproverId, Guid.NewGuid());
            notificationDirectory.Map(administratorEmployeeId, administratorUserId);

            var roleDirectory = new FakeRoleRecipientDirectory();
            roleDirectory.SetRole(
                ApprovalNotificationDispatcher.SystemAdministratorRoleName,
                [administratorEmployeeId]);

            var publisher = new NotificationServiceTests.RecordingPublisher();
            var notificationService = new NotificationService(
                new NotificationRepository(notificationsDb),
                notificationDirectory,
                publisher);

            var notificationDispatcher = new PpmpNotificationDispatcher(
                notificationService,
                NullLogger<PpmpNotificationDispatcher>.Instance,
                roleDirectory,
                directory);

            var coordinator = new PpmpApprovalCoordinator(
                ppmpService,
                approvalService,
                workflowService,
                notificationDispatcher);

            return new PpmpCoordinatorTestApp(
                planningDb,
                approvalsDb,
                notificationsDb,
                publisher,
                ppmpService,
                approvalService,
                coordinator,
                directory,
                fiscalYear,
                departmentId,
                requesterId,
                firstApproverId,
                secondApproverId,
                administratorEmployeeId,
                administratorUserId,
                inventoryItemId);
        }

        public async Task<PpmpResponse> CreateDraftPpmpAsync()
        {
            var ppmp = await PpmpService.CreateAsync(
                new CreatePpmpRequest(
                    FiscalYear.Id,
                    DepartmentId,
                    "PPMP-001",
                    null),
                RequesterId);

            var withItem = await PpmpService.AddItemAsync(
                ppmp.Id,
                new AddPpmpItemRequest(InventoryItemId, 2m, 10m),
                RequesterId);

            return withItem
                ?? throw new InvalidOperationException(
                    "The PPMP item could not be added.");
        }

        public async ValueTask DisposeAsync()
        {
            await PlanningDb.DisposeAsync();
            await ApprovalsDb.DisposeAsync();
            await NotificationsDb.DisposeAsync();
        }
    }

    private sealed class FakeNotificationRecipientDirectory
        : INotificationRecipientDirectory
    {
        private readonly Dictionary<Guid, Guid> _employeeUsers = [];

        public void Map(Guid employeeId, Guid userId) =>
            _employeeUsers[employeeId] = userId;

        public Task<Guid?> GetActiveUserIdByEmployeeIdAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Guid?>(
                _employeeUsers.TryGetValue(employeeId, out var userId)
                    ? userId
                    : null);
    }

    private sealed class FakeRoleRecipientDirectory
        : INotificationRoleRecipientDirectory
    {
        private readonly Dictionary<string, IReadOnlyList<Guid>> _roles = [];

        public void SetRole(string roleName, IReadOnlyList<Guid> employeeIds) =>
            _roles[roleName] = employeeIds;

        public Task<IReadOnlyList<Guid>> GetActiveEmployeeIdsByRoleNameAsync(
            string roleName,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                _roles.TryGetValue(roleName, out var employeeIds)
                    ? employeeIds
                    : []);
    }

    private sealed class FakeAccessContextProvider(AccessContext accessContext)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<AccessContext?>(accessContext);
    }

    private sealed class FakeDepartmentLookup(Guid departmentId)
        : IPlanningDepartmentLookup
    {
        public Task<PlanningDepartmentInfo?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<PlanningDepartmentInfo?>(
                id == departmentId
                    ? new PlanningDepartmentInfo(
                        departmentId, "DEPT-01", "Department", true)
                    : null);
    }

    private sealed class FakeInventoryLookup(Guid inventoryItemId)
        : IPlanningInventoryLookup
    {
        private readonly PlanningInventoryItemInfo _item = new(
            inventoryItemId,
            "ITEM-001",
            "ITEM-001 name",
            true,
            Guid.NewGuid(),
            "PCS",
            "Pieces",
            true);

        public Task<PlanningInventoryItemInfo?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<PlanningInventoryItemInfo?>(
                id == inventoryItemId ? _item : null);

        public Task<IReadOnlyDictionary<Guid, PlanningInventoryItemInfo>>
            GetByIdsAsync(
                IReadOnlyCollection<Guid> inventoryItemIds,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<Guid, PlanningInventoryItemInfo> result =
                inventoryItemIds.Contains(inventoryItemId)
                    ? new Dictionary<Guid, PlanningInventoryItemInfo>
                    {
                        [inventoryItemId] = _item
                    }
                    : new Dictionary<Guid, PlanningInventoryItemInfo>();

            return Task.FromResult(result);
        }
    }

    private sealed class FakeEmployeeLookup : IPlanningEmployeeLookup
    {
        public Task<IReadOnlyDictionary<Guid, PlanningEmployeeInfo>>
            GetByIdsAsync(
                IReadOnlyCollection<Guid> employeeIds,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<Guid, PlanningEmployeeInfo> result =
                new Dictionary<Guid, PlanningEmployeeInfo>();

            return Task.FromResult(result);
        }
    }

    private sealed class FakeUsageProvider : IPpmpUsageProvider
    {
        public Task<IReadOnlyDictionary<Guid, PpmpItemUsageInfo>> GetUsageAsync(
            IReadOnlyCollection<Guid> ppmpItemIds,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<Guid, PpmpItemUsageInfo> result =
                new Dictionary<Guid, PpmpItemUsageInfo>();

            return Task.FromResult(result);
        }
    }
}
