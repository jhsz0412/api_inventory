using Approvals.Application.DTOs.Approvals;
using Approvals.Application.DTOs.Workflows;
using Approvals.Application.Interfaces;
using Approvals.Application.Services;
using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;
using Approvals.Infrastructure.Persistence;
using Approvals.Infrastructure.Persistence.Repositories;
using BuildingBlocks.Application.Security;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.UnitTests.Approvals;

/// <summary>
/// Phase 5 department isolation for the Approvals module. The rules under test:
/// approval detail and audit history are visible to the owning department,
/// to global read, and to an employee assigned to a step of that approval.
/// Assigned approvers keep working across departments, while unassigned
/// employees cannot read, decide, or reconcile someone else's approval.
/// </summary>
public class ApprovalDepartmentVisibilityTests
{
    private const string GlobalReadPermission =
        AccessPermissions.DataGlobalRead;

    [Fact]
    public async Task GetByRequisitionIdAsync_SameDepartment_ReturnsApproval()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);
        var readerId = Guid.NewGuid();

        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(readerId, fixture.DepartmentId));

        var result = await service.GetByRequisitionIdAsync(fixture.RequisitionId);

        Assert.NotNull(result);
        Assert.Equal(fixture.DepartmentId, result!.DepartmentId);
    }

    [Fact]
    public async Task GetByRequisitionIdAsync_OtherDepartment_ReturnsNull()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(Guid.NewGuid(), Guid.NewGuid()));

        var result = await service.GetByRequisitionIdAsync(fixture.RequisitionId);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetByRequisitionIdAsync_GlobalRead_ReturnsOtherDepartmentApproval()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(
                Guid.NewGuid(),
                Guid.NewGuid(),
                GlobalReadPermission));

        var result = await service.GetByRequisitionIdAsync(fixture.RequisitionId);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task GetByRequisitionIdAsync_AssignedApproverInOtherDepartment_ReturnsApproval()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(
                fixture.FirstApproverId,
                Guid.NewGuid()));

        var result = await service.GetByRequisitionIdAsync(fixture.RequisitionId);

        Assert.NotNull(result);
        Assert.Contains(
            result!.Steps,
            step => step.ApproverEmployeeId == fixture.FirstApproverId);
    }

    [Fact]
    public async Task GetByRequisitionIdAsync_UnassignedEmployeeInThirdDepartment_ReturnsNull()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        // The employee approves in another department, but is not assigned to
        // this approval, so the assignment must not leak this record.
        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(Guid.NewGuid(), Guid.NewGuid()));

        var result = await service.GetByRequisitionIdAsync(fixture.RequisitionId);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetByRequisitionIdAsync_MissingAccessContext_ReturnsNull()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);
        var service = CreateApprovalService(context, null);

        Assert.Null(await service.GetByRequisitionIdAsync(
            fixture.RequisitionId));
    }

    [Fact]
    public async Task GetByRequisitionIdAsync_MissingDepartmentAndNotAssigned_ReturnsNull()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        // A null department must deny access, never widen it.
        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(Guid.NewGuid(), null));

        Assert.Null(await service.GetByRequisitionIdAsync(
            fixture.RequisitionId));
    }

    [Fact]
    public async Task GetByRequisitionIdAsync_MissingDepartmentButAssigned_ReturnsApproval()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        // The assigned task stays reachable even when the employee has no
        // current department.
        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(fixture.FirstApproverId, null));

        Assert.NotNull(await service.GetByRequisitionIdAsync(
            fixture.RequisitionId));
    }

    [Fact]
    public async Task Audit_SameDepartment_ReturnsHistory()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        var service = CreateAuditService(
            context,
            ApprovalsTestAccess.Create(Guid.NewGuid(), fixture.DepartmentId));

        var result = await service.GetByRequisitionIdAsync(
            fixture.RequisitionId);

        Assert.Single(result);
        Assert.Equal(fixture.DepartmentId, result.Single().DepartmentId);
    }

    [Fact]
    public async Task Audit_OtherDepartment_ReturnsEmpty()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        var service = CreateAuditService(
            context,
            ApprovalsTestAccess.Create(Guid.NewGuid(), Guid.NewGuid()));

        Assert.Empty(await service.GetByRequisitionIdAsync(
            fixture.RequisitionId));
    }

    [Fact]
    public async Task Audit_AssignedApproverInOtherDepartment_ReturnsHistory()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        var service = CreateAuditService(
            context,
            ApprovalsTestAccess.Create(fixture.FirstApproverId, Guid.NewGuid()));

        Assert.Single(await service.GetByRequisitionIdAsync(
            fixture.RequisitionId));
    }

    [Fact]
    public async Task Audit_GlobalRead_ReturnsOtherDepartmentHistory()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        var service = CreateAuditService(
            context,
            ApprovalsTestAccess.Create(
                Guid.NewGuid(),
                Guid.NewGuid(),
                GlobalReadPermission));

        Assert.Single(await service.GetByRequisitionIdAsync(
            fixture.RequisitionId));
    }

    [Fact]
    public async Task Audit_MissingAccessContext_ReturnsEmpty()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);
        var service = CreateAuditService(context, null);

        Assert.Empty(await service.GetByRequisitionIdAsync(
            fixture.RequisitionId));
    }

    [Fact]
    public async Task Audit_MissingDepartment_ReturnsEmpty()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        var service = CreateAuditService(
            context,
            ApprovalsTestAccess.Create(Guid.NewGuid(), null));

        Assert.Empty(await service.GetByRequisitionIdAsync(
            fixture.RequisitionId));
    }

    [Fact]
    public async Task WorkflowAudit_OtherDepartment_ReturnsEmpty()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var workflow = await SeedWorkflowAsync(context, departmentId);

        var service = CreateAuditService(
            context,
            ApprovalsTestAccess.Create(Guid.NewGuid(), Guid.NewGuid()));

        Assert.Empty(await service.GetByWorkflowIdAsync(workflow.Id));
    }

    [Fact]
    public async Task WorkflowAudit_GlobalRead_ReturnsHistory()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var workflow = await SeedWorkflowAsync(context, departmentId);

        var service = CreateAuditService(
            context,
            ApprovalsTestAccess.Create(
                Guid.NewGuid(),
                Guid.NewGuid(),
                GlobalReadPermission));

        Assert.Single(await service.GetByWorkflowIdAsync(workflow.Id));
    }

    [Fact]
    public async Task Workflow_GetById_OtherDepartment_ReturnsNull()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var workflow = await SeedWorkflowAsync(context, departmentId);

        var service = new ApprovalWorkflowService(
            new ApprovalsRepository(context),
            new FakeOrganizationDirectory().AddDepartment(departmentId),
            new FakeApprovalsAccessContextProvider(
                ApprovalsTestAccess.Create(Guid.NewGuid(), Guid.NewGuid())));

        Assert.Null(await service.GetByIdAsync(workflow.Id));
        Assert.Empty(await service.GetByDepartmentAsync(departmentId));
    }

    [Fact]
    public async Task Workflow_GetById_GlobalRead_ReturnsWorkflow()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var workflow = await SeedWorkflowAsync(context, departmentId);

        var service = new ApprovalWorkflowService(
            new ApprovalsRepository(context),
            new FakeOrganizationDirectory().AddDepartment(departmentId),
            new FakeApprovalsAccessContextProvider(
                ApprovalsTestAccess.Create(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    GlobalReadPermission)));

        var result = await service.GetByIdAsync(workflow.Id);

        Assert.NotNull(result);
        Assert.Single(await service.GetByDepartmentAsync(departmentId));
    }

    [Fact]
    public async Task ApproveAsync_AssignedApproverInOtherDepartment_CompletesStep()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context, approverCount: 2);

        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(fixture.FirstApproverId, Guid.NewGuid()));

        var result = await service.ApproveAsync(
            fixture.RequisitionId,
            fixture.FirstApproverId,
            new ApprovalActionRequest { Comments = "Approved cross-department." });

        Assert.False(result.IsCompleted);
        Assert.Equal(
            fixture.SecondApproverId,
            result.CurrentApproverEmployeeId);

        var second = await service.ApproveAsync(
            fixture.RequisitionId,
            fixture.SecondApproverId,
            new ApprovalActionRequest());

        Assert.True(second.IsCompleted);
    }

    [Fact]
    public async Task ApproveAsync_UnassignedEmployeeWithPermission_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);
        var unassignedId = Guid.NewGuid();

        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(unassignedId, fixture.DepartmentId));

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.ApproveAsync(
                fixture.RequisitionId,
                unassignedId,
                new ApprovalActionRequest()));
    }

    [Fact]
    public async Task ApproveAsync_GlobalReadOnlyUser_DoesNotGainApprovalAuthority()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);
        var globalReaderId = Guid.NewGuid();

        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(
                globalReaderId,
                fixture.DepartmentId,
                GlobalReadPermission));

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.ApproveAsync(
                fixture.RequisitionId,
                globalReaderId,
                new ApprovalActionRequest()));
    }

    [Fact]
    public async Task RejectAsync_UnassignedEmployee_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);
        var unassignedId = Guid.NewGuid();

        var service = CreateApprovalService(
            context,
            ApprovalsTestAccess.Create(unassignedId, fixture.DepartmentId));

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.RejectAsync(
                fixture.RequisitionId,
                unassignedId,
                new ApprovalActionRequest()));
    }

    [Fact]
    public async Task Inbox_OtherEmployeeAssignedTask_ReturnsEmpty()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context);

        var service = new ApprovalInboxService(
            new ApprovalsRepository(context),
            new FakeRequisitionLookup().Add(
                fixture.RequisitionId,
                "REQ-202612-0001",
                fixture.DepartmentId,
                fixture.RequesterId,
                DateTime.UtcNow),
            new FakePpmpLookup(),
            new FakeOrganizationDirectory()
                .AddDepartment(fixture.DepartmentId, "Administration"));

        var assignedInbox = await service.GetPendingForEmployeeAsync(
            fixture.FirstApproverId, 1, 20);
        var otherInbox = await service.GetPendingForEmployeeAsync(
            Guid.NewGuid(), 1, 20);

        Assert.Single(assignedInbox.Items);
        Assert.Empty(otherInbox.Items);
        Assert.Equal(1, assignedInbox.TotalCount);
        Assert.Equal(0, otherInbox.TotalCount);
    }

    [Fact]
    public async Task ApproveAsync_ReconciliationByUnassignedEmployee_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context, approve: true);
        var requisitionId = fixture.RequisitionId;

        var requisitionService = new RecordingRequisitionService(
            CreateRequisition(requisitionId, fixture.RequesterId,
                fixture.DepartmentId, "Submitted"));

        var coordinator = new RequisitionApprovalCoordinator(
            requisitionService,
            CreateApprovalService(context, null),
            new NoWorkflowService());

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            coordinator.ApproveAsync(
                requisitionId,
                Guid.NewGuid(),
                new ApprovalActionRequest()));

        Assert.Equal(0, requisitionService.ApproveCalls);
        Assert.Equal(1, await context.ApprovalAuditLogs.CountAsync());
    }

    [Fact]
    public async Task ApproveAsync_ReconciliationByDecidingApprover_SucceedsWithoutNewDecision()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(context, approve: true);
        var requisitionId = fixture.RequisitionId;

        var requisitionService = new RecordingRequisitionService(
            CreateRequisition(requisitionId, fixture.RequesterId,
                fixture.DepartmentId, "Submitted"));

        var coordinator = new RequisitionApprovalCoordinator(
            requisitionService,
            CreateApprovalService(context, null),
            new NoWorkflowService());

        var result = await coordinator.ApproveAsync(
            requisitionId,
            fixture.FirstApproverId,
            new ApprovalActionRequest { Comments = "Retry." });

        Assert.NotNull(result);
        Assert.Equal(1, requisitionService.ApproveCalls);

        // The recovery only moves the requisition status. The recorded
        // decision and audit history stay exactly as they were.
        Assert.Equal(1, await context.ApprovalAuditLogs.CountAsync());

        var approval = await context.RequisitionApprovals
            .Include(x => x.Steps)
            .SingleAsync();

        Assert.True(approval.IsCompleted);
        Assert.Equal(
            ApprovalStepStatus.Approved,
            approval.Steps.Single().Status);
    }

    [Fact]
    public async Task RejectAsync_ReconciliationByAnotherApprover_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(
            context, approverCount: 2, reject: true);

        var requisitionId = fixture.RequisitionId;

        var requisitionService = new RecordingRequisitionService(
            CreateRequisition(requisitionId, fixture.RequesterId,
                fixture.DepartmentId, "Submitted"));

        var coordinator = new RequisitionApprovalCoordinator(
            requisitionService,
            CreateApprovalService(context, null),
            new NoWorkflowService());

        // The second approver never recorded the rejection, so they cannot
        // trigger the requisition reconciliation.
        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            coordinator.RejectAsync(
                requisitionId,
                fixture.SecondApproverId,
                new ApprovalActionRequest()));

        Assert.Equal(0, requisitionService.RejectCalls);
    }

    [Fact]
    public async Task RejectAsync_ReconciliationByRejectingApprover_Succeeds()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var fixture = await SeedApprovalAsync(
            context, approverCount: 2, reject: true);

        var requisitionId = fixture.RequisitionId;

        var requisitionService = new RecordingRequisitionService(
            CreateRequisition(requisitionId, fixture.RequesterId,
                fixture.DepartmentId, "Submitted"));

        var coordinator = new RequisitionApprovalCoordinator(
            requisitionService,
            CreateApprovalService(context, null),
            new NoWorkflowService());

        var result = await coordinator.RejectAsync(
            requisitionId,
            fixture.FirstApproverId,
            new ApprovalActionRequest());

        Assert.NotNull(result);
        Assert.Equal(1, requisitionService.RejectCalls);
        Assert.Equal(1, await context.ApprovalAuditLogs.CountAsync());
    }

    private static RequisitionApprovalService CreateApprovalService(
        ApprovalsDbContext context,
        AccessContext? accessContext)
    {
        return new RequisitionApprovalService(
            new ApprovalsRepository(context),
            new FakeOrganizationDirectory(),
            new FakeApprovalsAccessContextProvider(accessContext));
    }

    private static ApprovalAuditService CreateAuditService(
        ApprovalsDbContext context,
        AccessContext? accessContext)
    {
        return new ApprovalAuditService(
            new ApprovalsRepository(context),
            new FakeOrganizationDirectory(),
            new FakeApprovalsAccessContextProvider(accessContext));
    }

    private static async Task<ApprovalFixture> SeedApprovalAsync(
        ApprovalsDbContext context,
        int approverCount = 1,
        bool approve = false,
        bool reject = false)
    {
        var departmentId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();
        var firstApproverId = Guid.NewGuid();
        var secondApproverId = Guid.NewGuid();

        var steps = approverCount == 1
            ? new[] { (firstApproverId, 1) }
            : new[] { (firstApproverId, 1), (secondApproverId, 2) };

        var approval = new RequisitionApproval(
            requisitionId, departmentId, steps);

        if (approve)
        {
            foreach (var (approverId, _) in steps)
                approval.ApproveCurrentStep(approverId);
        }

        if (reject)
            approval.RejectCurrentStep(firstApproverId);

        context.RequisitionApprovals.Add(approval);
        context.ApprovalAuditLogs.Add(new ApprovalAuditLog(
            firstApproverId,
            ApprovalAuditAction.ApprovalStarted,
            requisitionApprovalId: approval.Id,
            requisitionId: requisitionId,
            departmentId: departmentId,
            previousStatus: "Submitted",
            newStatus: "PendingApproval"));

        await context.SaveChangesAsync();

        return new ApprovalFixture(
            requisitionId,
            departmentId,
            requesterId,
            firstApproverId,
            secondApproverId);
    }

    private static async Task<DepartmentApprovalWorkflow> SeedWorkflowAsync(
        ApprovalsDbContext context,
        Guid departmentId)
    {
        var workflow = new DepartmentApprovalWorkflow(
            departmentId, "Department Workflow");

        workflow.AddStep(Guid.NewGuid(), 1);
        workflow.Activate();

        context.DepartmentApprovalWorkflows.Add(workflow);
        context.ApprovalAuditLogs.Add(new ApprovalAuditLog(
            Guid.NewGuid(),
            ApprovalAuditAction.WorkflowActivated,
            departmentId: departmentId,
            departmentApprovalWorkflowId: workflow.Id,
            previousStatus: "Inactive",
            newStatus: "Active"));

        await context.SaveChangesAsync();

        return workflow;
    }

    private static RequisitionResponse CreateRequisition(
        Guid requisitionId,
        Guid requesterId,
        Guid departmentId,
        string status)
    {
        return new RequisitionResponse(
            requisitionId,
            "REQ-202612-0001",
            requesterId,
            departmentId,
            Guid.NewGuid(),
            DateTime.UtcNow,
            "Office supplies",
            status,
            []);
    }

    private sealed record ApprovalFixture(
        Guid RequisitionId,
        Guid DepartmentId,
        Guid RequesterId,
        Guid FirstApproverId,
        Guid SecondApproverId);

    private sealed class RecordingRequisitionService(
        RequisitionResponse requisition) : IRequisitionService
    {
        public int ApproveCalls { get; private set; }

        public int RejectCalls { get; private set; }

        public Task<RequisitionResponse?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<RequisitionResponse?>(
                id == requisition.Id ? requisition : null);

        public Task<RequisitionResponse?> GetByIdForIntegrationAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<RequisitionResponse?>(
                id == requisition.Id ? requisition : null);

        public Task<bool> IsWritableByCurrentUserAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(requisitionId == requisition.Id);

        public Task<RequisitionResponse?> ApproveAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
        {
            ApproveCalls++;
            return Task.FromResult<RequisitionResponse?>(WithStatus("Approved"));
        }

        public Task<RequisitionResponse?> RejectAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
        {
            RejectCalls++;
            return Task.FromResult<RequisitionResponse?>(WithStatus("Rejected"));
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

        public Task<RequisitionResponse?> SubmitAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> ReturnForRevisionAsync(
            Guid requisitionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> CancelAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> FulfillAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> MarkFulfilledAfterDeliveryAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        private RequisitionResponse WithStatus(string status) =>
            new(
                requisition.Id,
                requisition.RequisitionNumber,
                requisition.RequestedByEmployeeId,
                requisition.DepartmentId,
                requisition.FiscalYearId,
                requisition.RequestedAtUtc,
                requisition.Purpose,
                status,
                []);
    }

    private sealed class NoWorkflowService : IApprovalWorkflowService
    {
        public Task<IReadOnlyList<ApprovalWorkflowDepartmentOption>> GetDepartmentOptionsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ApprovalWorkflowApproverOption>> GetApproverOptionsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<ApprovalWorkflowResponse>>
            GetByDepartmentAsync(
                Guid departmentId,
                ApprovalType? approvalType = null,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<ApprovalWorkflowResponse>>([]);

        public Task<IReadOnlyCollection<ApprovalWorkflowResponse>>
            GetByDepartmentForIntegrationAsync(
                Guid departmentId,
                ApprovalType approvalType = ApprovalType.Requisition,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<ApprovalWorkflowResponse>>([]);

        public Task<ApprovalWorkflowResponse> CreateAsync(
            CreateApprovalWorkflowRequest request,
            Guid actorEmployeeId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ApprovalWorkflowResponse?> GetByIdAsync(
            Guid workflowId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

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
    }
}
