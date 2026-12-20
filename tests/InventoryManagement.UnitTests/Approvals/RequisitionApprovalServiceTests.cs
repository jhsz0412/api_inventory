using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Exceptions;
using Approvals.Application.Interfaces;
using Approvals.Application.Services;
using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;
using Approvals.Infrastructure.Persistence;
using Approvals.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Approvals;

public class RequisitionApprovalServiceTests
{
    [Fact]
    public async Task ReturnAndResubmit_ClosesOldApprovalAndStartsFreshSequence()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();
        var departmentId = Guid.NewGuid();
        var firstApprover = Guid.NewGuid();
        var secondApprover = Guid.NewGuid();
        var requester = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();
        await SeedActiveWorkflowAsync(context, departmentId, firstApprover, secondApprover);
        var repository = new ApprovalsRepository(context);
        var service = CreateService(repository);

        var first = await service.StartAsync(requisitionId, departmentId, requester);
        var request = new ApprovalActionRequest { Comments = "Revise the item quantities." };
        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.ReturnAsync(requisitionId, secondApprover, request));
        var returned = await service.ReturnAsync(requisitionId, firstApprover, request);

        Assert.True(returned.IsCancelled);
        Assert.Null(returned.CurrentApproverEmployeeId);
        Assert.Equal(ApprovalStepStatus.Returned, returned.Steps[0].Status);
        Assert.Equal(request.Comments, returned.Steps[0].Comments);
        var inbox = await repository.GetPendingApprovalItemsByApproverAsync(firstApprover, null, 0, 10);
        Assert.Empty(inbox.Items);

        var resubmitted = await service.StartAsync(requisitionId, departmentId, requester);
        Assert.NotEqual(first.Id, resubmitted.Id);
        Assert.Equal(firstApprover, resubmitted.CurrentApproverEmployeeId);
        var current = await service.GetByRequisitionIdsAsync([requisitionId]);
        Assert.Equal(resubmitted.Id, current[requisitionId].Id);
        Assert.Equal(2, await context.RequisitionApprovals.CountAsync());
    }

    [Fact]
    public async Task StartAsync_CopiesActiveWorkflowSteps()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var firstApproverId = Guid.NewGuid();
        var secondApproverId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(
            context, departmentId, firstApproverId, secondApproverId);

        var service = CreateService(new ApprovalsRepository(context));

        var result = await service.StartAsync(
            requisitionId, departmentId, Guid.NewGuid());

        Assert.False(result.IsCompleted);
        Assert.False(result.IsRejected);
        Assert.Equal(firstApproverId, result.CurrentApproverEmployeeId);
        Assert.Equal([1, 2], result.Steps.Select(x => x.SequenceOrder));
        Assert.All(
            result.Steps,
            step => Assert.Equal(ApprovalStepStatus.Pending, step.Status));

        var startedAudit = await context.ApprovalAuditLogs.SingleAsync();
        Assert.Equal(ApprovalAuditAction.ApprovalStarted, startedAudit.Action);
        Assert.False(string.IsNullOrWhiteSpace(
            startedAudit.DepartmentApprovalWorkflowId?.ToString()));
    }

    [Fact]
    public async Task StartAsync_CalledTwice_ReturnsExistingApproval()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(context, departmentId, approverId);

        var service = CreateService(new ApprovalsRepository(context));

        var first = await service.StartAsync(
            requisitionId, departmentId, Guid.NewGuid());
        var second = await service.StartAsync(
            requisitionId, departmentId, Guid.NewGuid());

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await context.RequisitionApprovals.CountAsync());
    }

    [Fact]
    public async Task ApproveAsync_RequiresStepsInOrder_AndCompletesAfterAll()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var firstApproverId = Guid.NewGuid();
        var secondApproverId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(
            context, departmentId, firstApproverId, secondApproverId);

        var service = CreateService(new ApprovalsRepository(context));

        await service.StartAsync(requisitionId, departmentId, actorId);

        // The second approver cannot skip ahead while the first step is pending.
        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.ApproveAsync(
                requisitionId,
                secondApproverId,
                new ApprovalActionRequest()));

        var afterFirst = await service.ApproveAsync(
            requisitionId,
            firstApproverId,
            new ApprovalActionRequest { Comments = "First approval" });

        Assert.False(afterFirst.IsCompleted);
        Assert.Equal(secondApproverId, afterFirst.CurrentApproverEmployeeId);

        var afterSecond = await service.ApproveAsync(
            requisitionId,
            secondApproverId,
            new ApprovalActionRequest { Comments = "Final approval" });

        Assert.True(afterSecond.IsCompleted);
        Assert.False(afterSecond.IsRejected);
        Assert.NotNull(afterSecond.CompletedAtUtc);
        Assert.Null(afterSecond.CurrentApproverEmployeeId);
        Assert.All(
            afterSecond.Steps,
            step => Assert.Equal(ApprovalStepStatus.Approved, step.Status));

        Assert.True(await context.ApprovalAuditLogs.AnyAsync(x =>
            x.Action == ApprovalAuditAction.StepApproved &&
            x.SequenceOrder == 1));
        Assert.True(await context.ApprovalAuditLogs.AnyAsync(x =>
            x.Action == ApprovalAuditAction.StepApproved &&
            x.SequenceOrder == 2));
        Assert.True(await context.ApprovalAuditLogs.AnyAsync(x =>
            x.Action == ApprovalAuditAction.ApprovalCompleted));
    }

    [Fact]
    public async Task ApproveAsync_WrongEmployee_ThrowsAndDoesNotChangeState()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var assignedApproverId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(context, departmentId, assignedApproverId);

        var service = CreateService(new ApprovalsRepository(context));

        await service.StartAsync(requisitionId, departmentId, Guid.NewGuid());

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.ApproveAsync(
                requisitionId,
                Guid.NewGuid(),
                new ApprovalActionRequest()));

        var approval = await context.RequisitionApprovals
            .Include(x => x.Steps)
            .SingleAsync();

        Assert.False(approval.IsCompleted);
        Assert.Equal(
            ApprovalStepStatus.Pending,
            approval.Steps.Single().Status);
    }

    [Fact]
    public async Task RejectAsync_StopsProcessAndRecordsAudit()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(context, departmentId, approverId);

        var service = CreateService(new ApprovalsRepository(context));

        await service.StartAsync(requisitionId, departmentId, Guid.NewGuid());

        var result = await service.RejectAsync(
            requisitionId,
            approverId,
            new ApprovalActionRequest { Comments = "Please revise." });

        Assert.True(result.IsRejected);
        Assert.False(result.IsCompleted);
        Assert.NotNull(result.CompletedAtUtc);
        Assert.Equal(
            ApprovalStepStatus.Rejected,
            result.Steps.Single().Status);

        Assert.True(await context.ApprovalAuditLogs.AnyAsync(x =>
            x.Action == ApprovalAuditAction.StepRejected));
        Assert.True(await context.ApprovalAuditLogs.AnyAsync(x =>
            x.Action == ApprovalAuditAction.ApprovalRejected));
    }

    [Fact]
    public async Task ApproveAsync_AfterCompletion_ThrowsInvalidOperationException()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(context, departmentId, approverId);

        var service = CreateService(new ApprovalsRepository(context));

        await service.StartAsync(requisitionId, departmentId, Guid.NewGuid());
        await service.ApproveAsync(
            requisitionId, approverId, new ApprovalActionRequest());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ApproveAsync(
                requisitionId, approverId, new ApprovalActionRequest()));
    }

    [Fact]
    public async Task StartAsync_NoActiveWorkflow_ThrowsInvalidOperationException()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var service = CreateService(new ApprovalsRepository(context));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.StartAsync(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task ApproveAsync_WhenSaveDetectsConcurrencyConflict_PropagatesConflict()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();

        await SeedActiveWorkflowAsync(context, departmentId, approverId);

        var realRepository = new ApprovalsRepository(context);
        await CreateService(realRepository).StartAsync(
            requisitionId, departmentId, Guid.NewGuid());

        // Simulate the database detecting that another request already saved a
        // decision for the same step.
        var conflictRepository = new DelegatingApprovalsRepository(realRepository)
        {
            SaveOverride = _ => throw new ApprovalConflictException(
                "The approval was changed by another request.")
        };

        var service = CreateService(conflictRepository);

        await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            service.ApproveAsync(
                requisitionId,
                approverId,
                new ApprovalActionRequest()));
    }

    private static RequisitionApprovalService CreateService(
        IApprovalsRepository repository)
    {
        return new RequisitionApprovalService(
            repository,
            new FakeOrganizationDirectory(),
            new FakeApprovalsAccessContextProvider(null));
    }

    private static async Task SeedActiveWorkflowAsync(
        ApprovalsDbContext context,
        Guid departmentId,
        params Guid[] approverIds)
    {
        var workflow = new DepartmentApprovalWorkflow(
            departmentId, "Active Workflow");

        for (var i = 0; i < approverIds.Length; i++)
            workflow.AddStep(approverIds[i], i + 1);

        workflow.Activate();

        context.DepartmentApprovalWorkflows.Add(workflow);
        await context.SaveChangesAsync();
    }
}
