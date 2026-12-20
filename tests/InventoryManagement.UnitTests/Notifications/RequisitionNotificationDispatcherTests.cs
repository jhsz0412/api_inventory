using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Approvals;
using Approvals.Application.DTOs.Workflows;
using Approvals.Domain.Enums;
using InventoryManagement.Api.Integrations;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Requisitions.Application.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notifications.Application.Contracts;
using Notifications.Application.Services;
using Notifications.Domain.Enums;
using Notifications.Infrastructure.Persistence;
using Notifications.Infrastructure.Persistence.Repositories;
using Requisitions.Application.DTOs;

namespace InventoryManagement.UnitTests.Notifications;

/// <summary>
/// Verifies the generic approval notification rules for Requisition approvals:
/// only the assigned current approver, the next assigned approver, the creator,
/// or System Administrators are notified as appropriate, and retries are
/// idempotent.
/// </summary>
public class RequisitionNotificationDispatcherTests
{
    [Fact]
    public async Task Submitted_NotifiesOnlyTheCurrentAssignedApprover()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifySubmittedAsync(
            app.Requisition,
            app.Approval(
                stepOne: ApprovalStepStatus.Pending,
                stepTwo: ApprovalStepStatus.Pending),
            app.RequesterEmployeeId);

        var published = Assert.Single(app.Publisher.Published);

        Assert.Equal(app.FirstApproverUserId, published.RecipientUserId);
        Assert.Equal(app.FirstApproverEmployeeId, published.RecipientEmployeeId);
        Assert.Equal(NotificationType.RequisitionSubmitted, published.Type);
        Assert.Equal(NotificationSeverity.Critical, published.Severity);
        Assert.Equal("Requisition submitted for approval", published.Title);
        Assert.Contains("REQ-2026-001", published.Message);
        Assert.Equal($"/requisitions/{app.Requisition.Id}", published.Route);
        Assert.Equal(app.DepartmentId, published.DepartmentId);

        // Neither another approver, the creator, an unrelated employee, nor an
        // employee from another department receives the submission alert.
        Assert.DoesNotContain(
            app.Publisher.Published,
            notification =>
                notification.RecipientEmployeeId == app.SecondApproverEmployeeId ||
                notification.RecipientEmployeeId == app.RequesterEmployeeId ||
                notification.RecipientEmployeeId == app.UnrelatedEmployeeId ||
                notification.RecipientEmployeeId == app.OtherDepartmentEmployeeId);
    }

    [Fact]
    public async Task Submitted_Retry_DoesNotCreateDuplicateNotification()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync();
        var approval = app.Approval(
            stepOne: ApprovalStepStatus.Pending,
            stepTwo: ApprovalStepStatus.Pending);

        await app.Dispatcher.NotifySubmittedAsync(
            app.Requisition, approval, app.RequesterEmployeeId);
        await app.Dispatcher.NotifySubmittedAsync(
            app.Requisition, approval, app.RequesterEmployeeId);

        Assert.Equal(1, await app.Db.Notifications.CountAsync());
        Assert.Single(app.Publisher.Published);
    }

    [Fact]
    public async Task StepCompleted_NotifiesTheNextAssignedApprover()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyStepCompletedAsync(
            app.Requisition,
            app.Approval(
                stepOne: ApprovalStepStatus.Approved,
                stepTwo: ApprovalStepStatus.Pending),
            app.FirstApproverEmployeeId);

        var published = Assert.Single(app.Publisher.Published);

        Assert.Equal(app.SecondApproverUserId, published.RecipientUserId);
        Assert.Equal(NotificationType.RequisitionStepCompleted, published.Type);
        Assert.Equal("Requisition approval step completed", published.Title);
        Assert.Contains("REQ-2026-001", published.Message);
        Assert.Equal($"/requisitions/{app.Requisition.Id}", published.Route);
    }

    [Fact]
    public async Task FullyApproved_NotifiesTheRequisitionCreator()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyFullyApprovedAsync(
            app.Requisition,
            app.Approval(
                stepOne: ApprovalStepStatus.Approved,
                stepTwo: ApprovalStepStatus.Approved,
                isCompleted: true),
            app.SecondApproverEmployeeId);

        var published = Assert.Single(app.Publisher.Published);

        Assert.Equal(app.RequesterUserId, published.RecipientUserId);
        Assert.Equal(NotificationType.RequisitionFullyApproved, published.Type);
        Assert.Equal(NotificationSeverity.Standard, published.Severity);
        Assert.Equal("Requisition fully approved", published.Title);
        Assert.Contains("REQ-2026-001", published.Message);
        Assert.Equal($"/requisitions/{app.Requisition.Id}", published.Route);
    }

    [Fact]
    public async Task Rejected_NotifiesTheRequisitionCreator()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifyRejectedAsync(
            app.Requisition,
            app.Approval(
                stepOne: ApprovalStepStatus.Rejected,
                stepTwo: ApprovalStepStatus.Pending,
                isRejected: true),
            app.FirstApproverEmployeeId);

        var published = Assert.Single(app.Publisher.Published);

        Assert.Equal(app.RequesterUserId, published.RecipientUserId);
        Assert.Equal(NotificationType.RequisitionRejected, published.Type);
        Assert.Equal(NotificationSeverity.Critical, published.Severity);
        Assert.Equal("Requisition rejected", published.Title);
        Assert.Contains("REQ-2026-001", published.Message);
    }

    [Fact]
    public async Task OtherDepartmentUser_CannotReadOrMarkTheNotification()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync();

        await app.Dispatcher.NotifySubmittedAsync(
            app.Requisition,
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

        Assert.Equal(
            1,
            await app.Service.GetUnreadCountAsync(app.FirstApproverUserId));
    }

    [Fact]
    public async Task NoValidApprover_NotifiesOnlySystemAdministrators()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync();
        var workflow = app.Workflow(activeApprover: false);

        Assert.False(await app.Dispatcher.IsValidApproverAsync(
            app.Requisition, app.FirstApproverEmployeeId, default));

        await app.Dispatcher.NotifyNoValidApproverAsync(workflow);
        await app.Dispatcher.NotifyNoValidApproverAsync(workflow);

        var notification = await app.Db.Notifications.SingleAsync();

        Assert.Equal(app.AdministratorUserId, notification.RecipientUserId);
        Assert.Equal(app.AdministratorEmployeeId, notification.RecipientEmployeeId);
        Assert.Equal(
            NotificationType.ApprovalWorkflowNoValidApprover,
            notification.Type);
        Assert.Equal(NotificationSeverity.Critical, notification.Severity);
        Assert.Equal("Approval workflow has no valid approver", notification.Title);
        Assert.Contains("Requisition", notification.Message);
        Assert.Equal("/approvals/workflows", notification.Route);
        Assert.Equal(
            ApprovalNotificationDispatcher.SystemAdministratorRoleName,
            app.LastRequestedRole);

        Assert.DoesNotContain(
            app.Publisher.Published,
            item =>
                item.RecipientEmployeeId == app.FirstApproverEmployeeId ||
                item.RecipientEmployeeId == app.RequesterEmployeeId);
    }

    [Fact]
    public async Task ActiveAssignedEmployee_IsAValidApprover()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync();

        Assert.True(
            await app.Dispatcher.IsValidApproverAsync(
                app.Requisition, app.FirstApproverEmployeeId, default));
    }

    [Fact]
    public async Task FullyApproved_NotifiesCreatorAndOnlyEligibleProcessingEmployees()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync();
        await using var identity = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await using var organization = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var processingDepartment = Guid.NewGuid();
        var reader = new Permission { Code = "fulfillment.read" };
        var acceptor = new Permission { Code = "fulfillment.accept" };
        var fullRole = new Role { Name = "Processor" };
        var readRole = new Role { Name = "Viewer" };
        var acceptOnlyRole = new Role { Name = "Accept only" };
        identity.Permissions.AddRange(reader, acceptor);
        identity.Roles.AddRange(fullRole, readRole, acceptOnlyRole);
        identity.RolePermissions.AddRange(
            new RolePermission { RoleId = fullRole.Id, PermissionId = reader.Id },
            new RolePermission { RoleId = fullRole.Id, PermissionId = acceptor.Id },
            new RolePermission { RoleId = readRole.Id, PermissionId = reader.Id },
            new RolePermission { RoleId = acceptOnlyRole.Id, PermissionId = acceptor.Id });

        var processor = AddEmployee(processingDepartment, fullRole);
        AddEmployee(app.OtherDepartmentId, fullRole);
        AddEmployee(processingDepartment, readRole);
        AddEmployee(processingDepartment, acceptOnlyRole);
        AddEmployee(processingDepartment, fullRole, activeEmployee: false);
        AddEmployee(processingDepartment, fullRole, activeUser: false);
        var creator = AddEmployee(processingDepartment, fullRole);
        await identity.SaveChangesAsync();
        await organization.SaveChangesAsync();

        var dispatcher = new RequisitionNotificationDispatcher(app.Service,
            processingDepartments: new FixedProcessingDepartment(processingDepartment),
            recipientDirectory: new NotificationRecipientDirectory(identity, organization));
        var requisition = app.Requisition with { RequestedByEmployeeId = creator.EmployeeId };
        var approval = app.Approval(ApprovalStepStatus.Approved, ApprovalStepStatus.Approved, isCompleted: true);

        for (var attempt = 0; attempt < 2; attempt++)
            await dispatcher.NotifyFullyApprovedAsync(requisition, approval, app.SecondApproverEmployeeId);

        var sent = app.Publisher.Published;
        Assert.Equal(2, sent.Count);
        Assert.Equal(creator.Id, Assert.Single(sent, item => item.Type == NotificationType.RequisitionFullyApproved).RecipientUserId);
        var processing = Assert.Single(sent, item => item.Type == NotificationType.RequisitionReadyForProcessing);
        Assert.Equal(processor.Id, processing.RecipientUserId);
        Assert.Equal(processingDepartment, processing.DepartmentId);
        Assert.Equal($"/requisitions/{requisition.Id}/fulfillment", processing.Route);

        User AddEmployee(Guid department, Role role, bool activeEmployee = true, bool activeUser = true)
        {
            var number = Guid.NewGuid().ToString("N")[..12];
            var employee = new Employee(number, "Test", "Employee", department);
            if (!activeEmployee)
                employee.Deactivate();
            organization.Employees.Add(employee);

            var user = new User { EmployeeId = employee.Id, UserName = number, IsActive = activeUser };
            identity.Users.Add(user);
            identity.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
            app.MapRecipient(employee.Id, user.Id);
            return user;
        }
    }

    [Fact]
    public async Task FullyApproved_WhenProcessingDepartmentMissing_NotifiesAdministratorsOnce()
    {
        await using var app = await RequisitionNotificationTestApp.CreateAsync();
        await using var identity = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await using var organization = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var dispatcher = new RequisitionNotificationDispatcher(
            app.Service,
            roleRecipientDirectory: app.RoleDirectory,
            processingDepartments: new FixedProcessingDepartment(null),
            recipientDirectory: new NotificationRecipientDirectory(identity, organization));
        var approval = app.Approval(
            ApprovalStepStatus.Approved,
            ApprovalStepStatus.Approved,
            isCompleted: true);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            await dispatcher.NotifyFullyApprovedAsync(
                app.Requisition, approval, app.SecondApproverEmployeeId);
        }

        var sent = app.Publisher.Published;
        var admin = Assert.Single(
            sent,
            item => item.RecipientEmployeeId == app.AdministratorEmployeeId);
        Assert.Equal(app.AdministratorUserId, admin.RecipientUserId);
        Assert.Equal(
            NotificationType.ProcessingDepartmentConfigurationMissing,
            admin.Type);
        Assert.Equal(NotificationSeverity.Critical, admin.Severity);
        Assert.Equal("Processing department is not configured", admin.Title);
        Assert.Equal("/organization/departments", admin.Route);
        Assert.Equal(2, sent.Count);
        Assert.DoesNotContain(
            sent,
            item => item.Type == NotificationType.RequisitionReadyForProcessing);
    }

    private sealed class FixedProcessingDepartment(Guid? departmentId) : IProcessingDepartmentDirectory
    {
        public Task<Guid?> GetProcessingDepartmentIdAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(departmentId);
    }

    private sealed class RequisitionNotificationTestApp : IAsyncDisposable
    {
        private RequisitionNotificationTestApp(
            NotificationsDbContext db,
            RecordingPublisherHolder holder,
            RequisitionNotificationDispatcher dispatcher,
            FakeDirectory directory,
            FakeRoleDirectory roleDirectory,
            FakeOrganizationDirectory organizationDirectory)
        {
            Db = db;
            Publisher = holder.Publisher;
            Service = holder.Service;
            Dispatcher = dispatcher;
            Directory = directory;
            RoleDirectory = roleDirectory;
            OrganizationDirectory = organizationDirectory;
        }

        public NotificationsDbContext Db { get; }

        public NotificationServiceTests.RecordingPublisher Publisher { get; }

        public NotificationService Service { get; }

        public void MapRecipient(Guid employeeId, Guid userId) => Directory.Map(employeeId, userId);

        public RequisitionNotificationDispatcher Dispatcher { get; }

        private FakeDirectory Directory { get; }

        public FakeRoleDirectory RoleDirectory { get; }

        public string? LastRequestedRole => RoleDirectory.LastRequestedRole;

        private FakeOrganizationDirectory OrganizationDirectory { get; }

        public Guid DepartmentId { get; } = Guid.NewGuid();

        public Guid OtherDepartmentId { get; } = Guid.NewGuid();

        public Guid RequesterEmployeeId { get; } = Guid.NewGuid();

        public Guid FirstApproverEmployeeId { get; } = Guid.NewGuid();

        public Guid SecondApproverEmployeeId { get; } = Guid.NewGuid();

        public Guid UnrelatedEmployeeId { get; } = Guid.NewGuid();

        public Guid OtherDepartmentEmployeeId { get; } = Guid.NewGuid();

        public Guid AdministratorEmployeeId { get; } = Guid.NewGuid();

        public Guid RequesterUserId { get; } = Guid.NewGuid();

        public Guid FirstApproverUserId { get; } = Guid.NewGuid();

        public Guid SecondApproverUserId { get; } = Guid.NewGuid();

        public Guid OtherDepartmentUserId { get; } = Guid.NewGuid();

        public Guid AdministratorUserId { get; } = Guid.NewGuid();

        public RequisitionResponse Requisition { get; private set; } = null!;

        public static async Task<RequisitionNotificationTestApp> CreateAsync()
        {
            var db = new NotificationsDbContext(
                new DbContextOptionsBuilder<NotificationsDbContext>()
                    .UseInMemoryDatabase($"requisition-notifications-{Guid.NewGuid():N}")
                    .Options);

            var directory = new FakeDirectory();
            var roleDirectory = new FakeRoleDirectory();
            var organizationDirectory = new FakeOrganizationDirectory();
            var publisher = new NotificationServiceTests.RecordingPublisher();
            var service = new NotificationService(
                new NotificationRepository(db), directory, publisher);
            var dispatcher = new RequisitionNotificationDispatcher(
                service,
                NullLogger<RequisitionNotificationDispatcher>.Instance,
                roleDirectory,
                organizationDirectory);

            var app = new RequisitionNotificationTestApp(
                db,
                new RecordingPublisherHolder(service, publisher),
                dispatcher,
                directory,
                roleDirectory,
                organizationDirectory);

            app.Directory.Map(app.RequesterEmployeeId, app.RequesterUserId);
            app.Directory.Map(app.FirstApproverEmployeeId, app.FirstApproverUserId);
            app.Directory.Map(app.SecondApproverEmployeeId, app.SecondApproverUserId);
            app.Directory.Map(
                app.OtherDepartmentEmployeeId,
                app.OtherDepartmentUserId);
            app.Directory.Map(app.AdministratorEmployeeId, app.AdministratorUserId);
            app.Directory.Map(app.UnrelatedEmployeeId, Guid.NewGuid());

            app.RoleDirectory.SetRole(
                ApprovalNotificationDispatcher.SystemAdministratorRoleName,
                [app.AdministratorEmployeeId]);

            app.OrganizationDirectory.AddEmployee(app.FirstApproverEmployeeId);
            app.OrganizationDirectory.AddEmployee(app.SecondApproverEmployeeId);

            app.Requisition = new RequisitionResponse(
                Guid.NewGuid(),
                "REQ-2026-001",
                app.RequesterEmployeeId,
                app.DepartmentId,
                Guid.NewGuid(),
                DateTime.UtcNow,
                "Office supplies",
                "Submitted",
                []);

            await Task.CompletedTask;
            return app;
        }

        public RequisitionApprovalResponse Approval(
            ApprovalStepStatus stepOne,
            ApprovalStepStatus stepTwo,
            bool isCompleted = false,
            bool isRejected = false)
        {
            return new RequisitionApprovalResponse
            {
                Id = Guid.NewGuid(),
                RequisitionId = Requisition.Id,
                DepartmentId = DepartmentId,
                IsCompleted = isCompleted,
                IsRejected = isRejected,
                StartedAtUtc = DateTime.UtcNow,
                CompletedAtUtc = isCompleted || isRejected
                    ? DateTime.UtcNow
                    : null,
                CurrentApproverEmployeeId =
                    stepOne == ApprovalStepStatus.Pending &&
                    !isCompleted && !isRejected
                        ? FirstApproverEmployeeId
                        : stepTwo == ApprovalStepStatus.Pending &&
                          !isCompleted && !isRejected
                            ? SecondApproverEmployeeId
                            : null,
                Steps =
                [
                    new RequisitionApprovalStepResponse
                    {
                        Id = Guid.NewGuid(),
                        ApproverEmployeeId = FirstApproverEmployeeId,
                        ApproverEmployeeName = "First Approver",
                        SequenceOrder = 1,
                        Status = stepOne
                    },
                    new RequisitionApprovalStepResponse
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

        public ApprovalWorkflowResponse Workflow(bool activeApprover)
        {
            OrganizationDirectory.SetActive(FirstApproverEmployeeId, activeApprover);

            return new ApprovalWorkflowResponse
            {
                Id = Guid.NewGuid(),
                DepartmentId = DepartmentId,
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
                        ApproverEmployeeId = FirstApproverEmployeeId,
                        ApproverEmployeeName = "First Approver",
                        SequenceOrder = 1
                    }
                ]
            };
        }

        public ValueTask DisposeAsync() => Db.DisposeAsync();

        private sealed record RecordingPublisherHolder(
            NotificationService Service,
            NotificationServiceTests.RecordingPublisher Publisher);

        private sealed class FakeDirectory
            : INotificationRecipientDirectory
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

        public sealed class FakeRoleDirectory
            : INotificationRoleRecipientDirectory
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

        private sealed class FakeOrganizationDirectory
            : IApprovalOrganizationDirectory
        {
            private readonly Dictionary<Guid, ApprovalEmployeeInfo> _employees = [];

            public void AddEmployee(Guid employeeId) =>
                _employees[employeeId] = new ApprovalEmployeeInfo(
                    employeeId,
                    "EMP-0001",
                    "Test",
                    null,
                    "Approver",
                    true);

            public void SetActive(Guid employeeId, bool isActive)
            {
                var employee = _employees[employeeId];
                _employees[employeeId] = employee with { IsActive = isActive };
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
                    _employees.Values.Where(x => x.IsActive).ToArray());
        }
    }
}
