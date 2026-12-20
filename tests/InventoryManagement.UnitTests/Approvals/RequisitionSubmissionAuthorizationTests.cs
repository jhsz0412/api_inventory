using Approvals.Application.DTOs.Approvals;
using Approvals.Application.DTOs.Workflows;
using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;
using BuildingBlocks.Application.Security;
using InventoryManagement.Api.Integrations;
using InventoryManagement.UnitTests.Requisitions;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.DTOs;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace InventoryManagement.UnitTests.Approvals;

/// <summary>
/// Phase 10A regression tests for requisition submission retries. The
/// idempotent path returns requisition and approval details, so it must apply
/// the caller-facing read rules before returning anything, and the recovery
/// path must still require department-scoped write authorization.
/// </summary>
public class RequisitionSubmissionAuthorizationTests
{
    private static readonly Guid OtherDepartmentId = Guid.NewGuid();

    [Fact]
    public async Task SubmitAsync_UnauthorizedCrossDepartmentSubmittedRequisition_ReturnsNullWithoutReadingApproval()
    {
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(
            app,
            OtherDepartmentId,
            RequisitionStatus.Submitted);

        var approvalService = new RecordingApprovalService(
            CreateApproval(other.Id));

        var coordinator = CreateCoordinator(
            app,
            CreateAccessContext(app.DepartmentId),
            approvalService);

        var result = await coordinator.SubmitAsync(
            other.Id,
            app.RequesterId);

        Assert.Null(result);
        Assert.Equal(0, approvalService.GetForIntegrationCalls);
        Assert.Equal(0, approvalService.StartCalls);
    }

    [Fact]
    public async Task SubmitAsync_UnauthorizedCrossDepartmentSubmittedRequisitionWithoutApproval_DoesNotStartApproval()
    {
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(
            app,
            OtherDepartmentId,
            RequisitionStatus.Submitted);

        var approvalService = new RecordingApprovalService(
            approval: null);

        var coordinator = CreateCoordinator(
            app,
            CreateAccessContext(app.DepartmentId),
            approvalService);

        var result = await coordinator.SubmitAsync(
            other.Id,
            app.RequesterId);

        Assert.Null(result);
        Assert.Equal(0, approvalService.StartCalls);
    }

    [Fact]
    public async Task SubmitAsync_GlobalReadOtherDepartmentWithoutApproval_DoesNotStartApproval()
    {
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(
            app,
            OtherDepartmentId,
            RequisitionStatus.Submitted);

        var approvalService = new RecordingApprovalService(
            approval: null);

        var coordinator = CreateCoordinator(
            app,
            CreateAccessContext(
                app.DepartmentId,
                AccessPermissions.DataGlobalRead),
            approvalService);

        var result = await coordinator.SubmitAsync(
            other.Id,
            app.RequesterId);

        // data.global.read authorizes reads, not the approval write that
        // completes a partial submission.
        Assert.Null(result);
        Assert.Equal(0, approvalService.StartCalls);
    }

    [Fact]
    public async Task SubmitAsync_GlobalReadOtherDepartmentWithApproval_ReturnsExistingDetails()
    {
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(
            app,
            OtherDepartmentId,
            RequisitionStatus.Submitted);

        var approvalService = new RecordingApprovalService(
            CreateApproval(other.Id));

        var coordinator = CreateCoordinator(
            app,
            CreateAccessContext(
                app.DepartmentId,
                AccessPermissions.DataGlobalRead),
            approvalService);

        var result = await coordinator.SubmitAsync(
            other.Id,
            app.RequesterId);

        Assert.NotNull(result);
        Assert.Equal(1, approvalService.GetForIntegrationCalls);
    }

    [Fact]
    public async Task SubmitAsync_AssignedApproverOtherDepartmentWithApproval_ReturnsExistingDetails()
    {
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(
            app,
            OtherDepartmentId,
            RequisitionStatus.Submitted);

        var assignedApproverId = Guid.NewGuid();
        app.Approvals.AssignedApprovers.Add((other.Id, assignedApproverId));

        var approvalService = new RecordingApprovalService(
            CreateApproval(other.Id));

        var coordinator = CreateCoordinator(
            app,
            CreateAccessContextWithEmployee(
                departmentId: Guid.NewGuid(),
                employeeId: assignedApproverId),
            approvalService);

        var result = await coordinator.SubmitAsync(
            other.Id,
            assignedApproverId);

        Assert.NotNull(result);
        Assert.Equal(1, approvalService.GetForIntegrationCalls);
    }

    [Fact]
    public async Task SubmitAsync_OwnDepartmentSubmittedRequisition_RetryReturnsExistingDetails()
    {
        await using var app = await RequisitionTestApp.CreateAsync();
        var own = await SeedRequisitionAsync(
            app,
            app.DepartmentId,
            RequisitionStatus.Submitted);

        var approvalService = new RecordingApprovalService(
            CreateApproval(own.Id));

        var coordinator = CreateCoordinator(
            app,
            CreateAccessContext(app.DepartmentId),
            approvalService);

        var result = await coordinator.SubmitAsync(
            own.Id,
            app.RequesterId);

        Assert.NotNull(result);
        Assert.Equal(1, approvalService.GetForIntegrationCalls);
        Assert.Equal(0, approvalService.StartCalls);
    }

    [Fact]
    public async Task SubmitAsync_OwnDepartmentSubmittedRequisitionWithoutApproval_RetryStartsApproval()
    {
        await using var app = await RequisitionTestApp.CreateAsync();
        var own = await SeedRequisitionAsync(
            app,
            app.DepartmentId,
            RequisitionStatus.Submitted);

        var approvalService = new RecordingApprovalService(
            approval: null);

        var coordinator = CreateCoordinator(
            app,
            CreateAccessContext(app.DepartmentId),
            approvalService);

        var result = await coordinator.SubmitAsync(
            own.Id,
            app.RequesterId);

        Assert.NotNull(result);
        Assert.Equal(1, approvalService.StartCalls);
    }

    private static RequisitionApprovalCoordinator CreateCoordinator(
        RequisitionTestApp app,
        AccessContext accessContext,
        IRequisitionApprovalService approvalService)
    {
        return new RequisitionApprovalCoordinator(
            app.CreateService(accessContext),
            approvalService,
            new ActiveWorkflowService());
    }

    private static AccessContext CreateAccessContext(
        Guid? departmentId,
        params string[] permissions)
    {
        return new AccessContext(
            Guid.NewGuid(),
            Guid.NewGuid(),
            departmentId,
            permissions);
    }

    private static AccessContext CreateAccessContextWithEmployee(
        Guid? departmentId,
        Guid employeeId,
        params string[] permissions)
    {
        return new AccessContext(
            Guid.NewGuid(),
            employeeId,
            departmentId,
            permissions);
    }

    private static RequisitionApprovalResponse CreateApproval(
        Guid requisitionId)
    {
        return new RequisitionApprovalResponse
        {
            Id = Guid.NewGuid(),
            RequisitionId = requisitionId,
            DepartmentId = Guid.NewGuid(),
            IsCompleted = false,
            IsRejected = false,
            StartedAtUtc = DateTime.UtcNow,
            Steps = []
        };
    }

    private static async Task<Requisition> SeedRequisitionAsync(
        RequisitionTestApp app,
        Guid departmentId,
        RequisitionStatus status)
    {
        var sequence = await app.Db.Requisitions.CountAsync() + 1;

        var requisition = new Requisition(
            Guid.NewGuid(),
            departmentId,
            app.FiscalYearId,
            "Seeded requisition");

        requisition.AssignRequisitionNumber(
            $"CS-26-12-{sequence:D3}");

        requisition.AddItem(new RequisitionItem(
            requisition.Id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            5m,
            10m));

        if (status == RequisitionStatus.Submitted)
            requisition.Submit();

        app.Db.Requisitions.Add(requisition);
        await app.Db.SaveChangesAsync();

        return requisition;
    }

    private sealed class RecordingApprovalService(
        RequisitionApprovalResponse? approval) : IRequisitionApprovalService
    {
        public int StartCalls { get; private set; }

        public int GetForIntegrationCalls { get; private set; }

        public Task<RequisitionApprovalResponse> StartAsync(
            Guid requisitionId,
            Guid departmentId,
            Guid actorEmployeeId,
            CancellationToken cancellationToken = default)
        {
            StartCalls++;
            return Task.FromResult(
                approval ?? CreateApproval(requisitionId));
        }

        public Task<RequisitionApprovalResponse?> GetByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<RequisitionApprovalResponse?>(
                requisitionId == approval?.RequisitionId ? approval : null);

        public Task<RequisitionApprovalResponse?>
            GetByRequisitionIdForIntegrationAsync(
                Guid requisitionId,
                CancellationToken cancellationToken = default)
        {
            GetForIntegrationCalls++;
            return Task.FromResult<RequisitionApprovalResponse?>(
                requisitionId == approval?.RequisitionId ? approval : null);
        }

        public Task<IReadOnlyDictionary<Guid, RequisitionApprovalResponse>>
            GetByRequisitionIdsAsync(
                IReadOnlyCollection<Guid> requisitionIds,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<
                IReadOnlyDictionary<Guid, RequisitionApprovalResponse>>(
                new Dictionary<Guid, RequisitionApprovalResponse>());

        public Task<bool> IsAssignedApproverAsync(
            Guid requisitionId,
            Guid employeeId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<RequisitionApprovalResponse> ApproveAsync(
            Guid requisitionId,
            Guid actorEmployeeId,
            ApprovalActionRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionApprovalResponse> ReturnAsync(
            Guid requisitionId, Guid actorEmployeeId, ApprovalActionRequest request,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<RequisitionApprovalResponse> CancelAsync(
            Guid requisitionId, Guid actorEmployeeId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<RequisitionApprovalResponse> RejectAsync(
            Guid requisitionId,
            Guid actorEmployeeId,
            ApprovalActionRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class ActiveWorkflowService : IApprovalWorkflowService
    {
        public Task<IReadOnlyList<ApprovalWorkflowDepartmentOption>> GetDepartmentOptionsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ApprovalWorkflowApproverOption>> GetApproverOptionsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ApprovalWorkflowResponse> CreateAsync(
            CreateApprovalWorkflowRequest request,
            Guid actorEmployeeId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ApprovalWorkflowResponse?> GetByIdAsync(
            Guid workflowId,
            CancellationToken cancellationToken = default) =>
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
            Task.FromResult<IReadOnlyCollection<ApprovalWorkflowResponse>>(
            [
                new ApprovalWorkflowResponse
                {
                    Id = Guid.NewGuid(),
                    DepartmentId = departmentId,
                    Name = "Test workflow",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                }
            ]);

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
