using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Services;
using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;
using Approvals.Infrastructure.Persistence;
using Approvals.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Approvals;

/// <summary>
/// PPMP approval snapshots: the chain is copied from the active PPMP workflow
/// when the PPMP is submitted, and later workflow edits never change it.
/// </summary>
public class PpmpApprovalServiceTests
{
    [Fact]
    public async Task StartAsync_CreatesSnapshotFromActivePpmpWorkflow()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var firstApprover = Guid.NewGuid();
        var secondApprover = Guid.NewGuid();
        var ppmpId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(
            context, departmentId, ApprovalType.Ppmp,
            firstApprover, secondApprover);

        var service = CreateService(context);

        var approval = await service.StartAsync(
            ppmpId, departmentId, actorId);

        Assert.False(approval.IsCompleted);
        Assert.False(approval.IsRejected);
        Assert.False(approval.IsCancelled);
        Assert.Equal(firstApprover, approval.CurrentApproverEmployeeId);
        Assert.Equal(
            [firstApprover, secondApprover],
            approval.Steps.Select(x => x.ApproverEmployeeId));
        Assert.All(approval.Steps, step =>
            Assert.Equal(ApprovalStepStatus.Pending, step.Status));

        var audit = Assert.Single(context.ApprovalAuditLogs);
        Assert.Equal(ApprovalAuditAction.ApprovalStarted, audit.Action);
        Assert.Equal(ApprovalType.Ppmp, audit.ApprovalType);
        Assert.Equal(ppmpId, audit.PpmpId);
        Assert.Equal(approval.Id, audit.PpmpApprovalId);
    }

    [Fact]
    public async Task StartAsync_NoActivePpmpWorkflow_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();

        // A requisition workflow must never be used for a PPMP.
        await SeedActiveWorkflowAsync(
            context, departmentId, ApprovalType.Requisition, requesterId);

        var service = CreateService(context);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.StartAsync(
                Guid.NewGuid(), departmentId, Guid.NewGuid()));
    }

    [Fact]
    public async Task StartAsync_Twice_ReturnsTheSameProcess()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var ppmpId = Guid.NewGuid();
        var approverId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(
            context, departmentId, ApprovalType.Ppmp, approverId);

        var service = CreateService(context);

        var first = await service.StartAsync(
            ppmpId, departmentId, Guid.NewGuid());
        var second = await service.StartAsync(
            ppmpId, departmentId, Guid.NewGuid());

        Assert.Equal(first.Id, second.Id);
        Assert.Single(context.PpmpApprovals);
    }

    [Fact]
    public async Task ApproveAsync_OutOfOrderApprover_IsRejected()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var firstApprover = Guid.NewGuid();
        var secondApprover = Guid.NewGuid();
        var ppmpId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(
            context, departmentId, ApprovalType.Ppmp,
            firstApprover, secondApprover);

        var service = CreateService(context);
        await service.StartAsync(ppmpId, departmentId, Guid.NewGuid());

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.ApproveAsync(
                ppmpId,
                secondApprover,
                new ApprovalActionRequest { Comments = "Out of order" }));
    }

    [Fact]
    public async Task ApproveAsync_FinalStep_CompletesTheProcess()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var firstApprover = Guid.NewGuid();
        var secondApprover = Guid.NewGuid();
        var ppmpId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(
            context, departmentId, ApprovalType.Ppmp,
            firstApprover, secondApprover);

        var service = CreateService(context);
        await service.StartAsync(ppmpId, departmentId, Guid.NewGuid());

        var afterFirst = await service.ApproveAsync(
            ppmpId,
            firstApprover,
            new ApprovalActionRequest());
        Assert.False(afterFirst.IsCompleted);
        Assert.Equal(secondApprover, afterFirst.CurrentApproverEmployeeId);

        var afterSecond = await service.ApproveAsync(
            ppmpId,
            secondApprover,
            new ApprovalActionRequest());

        Assert.True(afterSecond.IsCompleted);
        Assert.Null(afterSecond.CurrentApproverEmployeeId);
        Assert.Contains(
            context.ApprovalAuditLogs,
            log => log.Action == ApprovalAuditAction.ApprovalCompleted &&
                log.ApprovalType == ApprovalType.Ppmp);
    }

    [Fact]
    public async Task RejectAsync_ClosesTheProcessAsRejected()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var ppmpId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(
            context, departmentId, ApprovalType.Ppmp, approverId);

        var service = CreateService(context);
        await service.StartAsync(ppmpId, departmentId, Guid.NewGuid());

        var rejected = await service.RejectAsync(
            ppmpId,
            approverId,
            new ApprovalActionRequest { Comments = "Budget is wrong" });

        Assert.True(rejected.IsRejected);
        Assert.False(rejected.IsCompleted);
        Assert.Null(rejected.CurrentApproverEmployeeId);
        Assert.Contains(
            context.ApprovalAuditLogs,
            log => log.Action == ApprovalAuditAction.ApprovalRejected &&
                log.ApprovalType == ApprovalType.Ppmp);
    }

    [Fact]
    public async Task StartAsync_AfterWorkflowEdit_KeepsOriginalSnapshot()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var originalApprover = Guid.NewGuid();
        var replacementApprover = Guid.NewGuid();
        var ppmpId = Guid.NewGuid();

        var workflow = await SeedActiveWorkflowAsync(
            context, departmentId, ApprovalType.Ppmp, originalApprover);

        var service = CreateService(context);
        var started = await service.StartAsync(
            ppmpId, departmentId, Guid.NewGuid());

        // The department reconfigures its PPMP workflow after the submission.
        var replacement = new DepartmentApprovalWorkflow(
            departmentId, "PPMP Approval v2", ApprovalType.Ppmp);
        replacement.AddStep(replacementApprover, 1);

        workflow.Deactivate();
        workflow.ReplaceConfiguration(replacement.Name, replacement.Steps);
        context.DepartmentApprovalWorkflowSteps.AddRange(workflow.Steps);
        workflow.Activate();
        await context.SaveChangesAsync();

        context.ChangeTracker.Clear();

        var reloaded = await service.GetByPpmpIdForIntegrationAsync(ppmpId);

        Assert.NotNull(reloaded);
        Assert.Equal(started.Id, reloaded!.Id);
        Assert.Equal(
            originalApprover,
            Assert.Single(reloaded.Steps).ApproverEmployeeId);
    }

    [Fact]
    public async Task CancelActiveAsync_ClosesTheProcessAndAllowsResubmission()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var ppmpId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(
            context, departmentId, ApprovalType.Ppmp, approverId);

        var service = CreateService(context);
        var started = await service.StartAsync(
            ppmpId, departmentId, Guid.NewGuid());

        var cancelled = await service.CancelActiveAsync(
            ppmpId, Guid.NewGuid(), "Returned for revision");

        Assert.NotNull(cancelled);
        Assert.True(cancelled!.IsCancelled);
        Assert.False(cancelled.IsCompleted);
        Assert.Contains(
            context.ApprovalAuditLogs,
            log => log.Action == ApprovalAuditAction.ApprovalCancelled);

        // A PPMP that is resubmitted after being returned for revision starts a
        // fresh snapshot instead of reusing the closed process.
        var restarted = await service.StartAsync(
            ppmpId, departmentId, Guid.NewGuid());

        Assert.NotEqual(started.Id, restarted.Id);
        Assert.True(restarted.Steps.All(x =>
            x.Status == ApprovalStepStatus.Pending));
        Assert.Equal(2, context.PpmpApprovals.Count());
    }

    private static PpmpApprovalService CreateService(ApprovalsDbContext context)
    {
        return new PpmpApprovalService(
            new ApprovalsRepository(context),
            new FakeOrganizationDirectory(),
            new FakeApprovalsAccessContextProvider(null));
    }

    internal static async Task<DepartmentApprovalWorkflow>
        SeedActiveWorkflowAsync(
            ApprovalsDbContext context,
            Guid departmentId,
            ApprovalType approvalType,
            params Guid[] approverIds)
    {
        var suffix = approvalType == ApprovalType.Ppmp ? "PPMP" : "Requisition";
        var workflow = new DepartmentApprovalWorkflow(
            departmentId, $"{suffix} workflow", approvalType);

        for (var i = 0; i < approverIds.Length; i++)
            workflow.AddStep(approverIds[i], i + 1);

        workflow.Activate();

        context.DepartmentApprovalWorkflows.Add(workflow);
        await context.SaveChangesAsync();

        return workflow;
    }
}
