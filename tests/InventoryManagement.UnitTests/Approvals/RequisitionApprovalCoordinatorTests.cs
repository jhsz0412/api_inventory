using Approvals.Application.DTOs.Approvals;
using Approvals.Application.DTOs.Workflows;
using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;
using InventoryManagement.Api.Integrations;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.UnitTests.Approvals;

/// <summary>
/// Covers the coordinator rule that a requester can never approve or reject
/// their own requisition, even when they are assigned as an approver.
/// </summary>
public class RequisitionApprovalCoordinatorTests
{
    [Fact]
    public async Task ApproveAsync_RequesterIsApprover_ThrowsAndNeverCallsApprovalService()
    {
        var requisitionId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();

        var requisitionService = new FakeRequisitionService(
            CreateRequisition(requisitionId, requesterId, "Submitted"));

        var approvalService = new FakeRequisitionApprovalService(
            CreateApproval(requisitionId));

        var coordinator = new RequisitionApprovalCoordinator(
            requisitionService, approvalService, new FakeWorkflowService());

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            coordinator.ApproveAsync(
                requisitionId,
                requesterId,
                new ApprovalActionRequest()));

        Assert.Equal(0, approvalService.ApproveCalls);
    }

    [Fact]
    public async Task RejectAsync_RequesterIsApprover_ThrowsAndNeverCallsApprovalService()
    {
        var requisitionId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();

        var requisitionService = new FakeRequisitionService(
            CreateRequisition(requisitionId, requesterId, "Submitted"));

        var approvalService = new FakeRequisitionApprovalService(
            CreateApproval(requisitionId));

        var coordinator = new RequisitionApprovalCoordinator(
            requisitionService, approvalService, new FakeWorkflowService());

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            coordinator.RejectAsync(
                requisitionId,
                requesterId,
                new ApprovalActionRequest()));

        Assert.Equal(0, approvalService.RejectCalls);
    }

    [Fact]
    public async Task ApproveAsync_DifferentEmployee_DelegatesToApprovalService()
    {
        var requisitionId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();
        var approverId = Guid.NewGuid();

        var requisitionService = new FakeRequisitionService(
            CreateRequisition(requisitionId, requesterId, "Submitted"));

        var approvalService = new FakeRequisitionApprovalService(
            CreateApproval(requisitionId));

        var coordinator = new RequisitionApprovalCoordinator(
            requisitionService, approvalService, new FakeWorkflowService());

        var result = await coordinator.ApproveAsync(
            requisitionId,
            approverId,
            new ApprovalActionRequest());

        Assert.NotNull(result);
        Assert.Equal(1, approvalService.ApproveCalls);
    }

    private static RequisitionResponse CreateRequisition(
        Guid requisitionId,
        Guid requesterId,
        string status)
    {
        return new RequisitionResponse(
            requisitionId,
            "REQ-202612-0001",
            requesterId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTime.UtcNow,
            "Office supplies",
            status,
            []);
    }

    private static RequisitionApprovalResponse CreateApproval(Guid requisitionId)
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

    private sealed class FakeRequisitionService(
        RequisitionResponse requisition) : IRequisitionService
    {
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

        public Task<RequisitionResponse?> ApproveAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> RejectAsync(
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
    }

    private sealed class FakeRequisitionApprovalService(
        RequisitionApprovalResponse approval) : IRequisitionApprovalService
    {
        public int ApproveCalls { get; private set; }

        public int RejectCalls { get; private set; }

        public Task<RequisitionApprovalResponse?> GetByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<RequisitionApprovalResponse?>(
                requisitionId == approval.RequisitionId ? approval : null);

        public Task<RequisitionApprovalResponse?>
            GetByRequisitionIdForIntegrationAsync(
                Guid requisitionId,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<RequisitionApprovalResponse?>(
                requisitionId == approval.RequisitionId ? approval : null);

        public Task<IReadOnlyDictionary<Guid, RequisitionApprovalResponse>>
            GetByRequisitionIdsAsync(
                IReadOnlyCollection<Guid> requisitionIds,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, RequisitionApprovalResponse>>(
                requisitionIds.Contains(approval.RequisitionId)
                    ? new Dictionary<Guid, RequisitionApprovalResponse>
                    {
                        [approval.RequisitionId] = approval
                    }
                    : new Dictionary<Guid, RequisitionApprovalResponse>());

        public Task<RequisitionApprovalResponse> ApproveAsync(
            Guid requisitionId,
            Guid actorEmployeeId,
            ApprovalActionRequest request,
            CancellationToken cancellationToken = default)
        {
            ApproveCalls++;
            return Task.FromResult(approval);
        }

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
            CancellationToken cancellationToken = default)
        {
            RejectCalls++;
            return Task.FromResult(approval);
        }

        public Task<RequisitionApprovalResponse> StartAsync(
            Guid requisitionId,
            Guid departmentId,
            Guid actorEmployeeId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> IsAssignedApproverAsync(
            Guid requisitionId,
            Guid employeeId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(requisitionId == approval.RequisitionId);
    }

    private sealed class FakeWorkflowService : IApprovalWorkflowService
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
            Task.FromResult<IReadOnlyCollection<ApprovalWorkflowResponse>>([]);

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
