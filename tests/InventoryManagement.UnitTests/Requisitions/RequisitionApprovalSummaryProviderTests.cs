using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;
using InventoryManagement.Api.Integrations;

namespace InventoryManagement.UnitTests.Requisitions;

public class RequisitionApprovalSummaryProviderTests
{
    [Fact]
    public async Task GetSummariesAsync_UsesFinalApprovedStepAsApprovedBy()
    {
        // Arrange
        var requisitionId = Guid.NewGuid();
        var firstApproverId = Guid.NewGuid();
        var finalApproverId = Guid.NewGuid();
        var firstActedAtUtc = DateTime.UtcNow.AddHours(-2);
        var finalActedAtUtc = DateTime.UtcNow.AddHours(-1);

        var approval = new RequisitionApprovalResponse
        {
            RequisitionId = requisitionId,
            IsCompleted = true,
            IsRejected = false,
            Steps =
            [
                new RequisitionApprovalStepResponse
                {
                    ApproverEmployeeId = firstApproverId,
                    SequenceOrder = 1,
                    Status = ApprovalStepStatus.Approved,
                    ActedAtUtc = firstActedAtUtc
                },
                new RequisitionApprovalStepResponse
                {
                    ApproverEmployeeId = finalApproverId,
                    SequenceOrder = 2,
                    Status = ApprovalStepStatus.Approved,
                    ActedAtUtc = finalActedAtUtc
                }
            ]
        };

        var provider = new RequisitionApprovalSummaryProvider(
            new StubApprovalService(approval));

        // Act
        var summaries = await provider.GetSummariesAsync([requisitionId]);

        // Assert
        var summary = Assert.Single(summaries).Value;
        Assert.True(summary.IsCompleted);
        Assert.Equal(finalApproverId, summary.ApprovedByEmployeeId);
        Assert.Equal(finalActedAtUtc, summary.ApprovedAtUtc);
    }

    [Fact]
    public async Task GetSummariesAsync_LeavesApprovedByEmptyWhenNotCompleted()
    {
        // Arrange
        var requisitionId = Guid.NewGuid();

        var approval = new RequisitionApprovalResponse
        {
            RequisitionId = requisitionId,
            IsCompleted = false,
            IsRejected = false,
            CurrentApproverEmployeeId = Guid.NewGuid(),
            Steps =
            [
                new RequisitionApprovalStepResponse
                {
                    ApproverEmployeeId = Guid.NewGuid(),
                    SequenceOrder = 1,
                    Status = ApprovalStepStatus.Pending
                }
            ]
        };

        var provider = new RequisitionApprovalSummaryProvider(
            new StubApprovalService(approval));

        // Act
        var summaries = await provider.GetSummariesAsync([requisitionId]);

        // Assert
        var summary = Assert.Single(summaries).Value;
        Assert.False(summary.IsCompleted);
        Assert.Null(summary.ApprovedByEmployeeId);
        Assert.Null(summary.ApprovedAtUtc);
    }

    private sealed class StubApprovalService(
        RequisitionApprovalResponse approval) : IRequisitionApprovalService
    {
        public Task<RequisitionApprovalResponse> StartAsync(
            Guid requisitionId,
            Guid departmentId,
            Guid actorEmployeeId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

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

        public Task<bool> IsAssignedApproverAsync(
            Guid requisitionId,
            Guid employeeId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(requisitionId == approval.RequisitionId);
    }
}
