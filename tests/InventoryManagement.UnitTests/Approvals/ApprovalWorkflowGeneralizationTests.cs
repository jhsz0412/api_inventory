using Approvals.Application.DTOs.Workflows;
using Approvals.Application.Exceptions;
using Approvals.Application.Services;
using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using Approvals.Infrastructure.Persistence;
using Approvals.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Approvals;

/// <summary>
/// Generalization rules: a department owns one workflow per approval type, and
/// activation of one type never disturbs the other.
/// </summary>
public class ApprovalWorkflowGeneralizationTests
{
    [Fact]
    public async Task CreateAsync_PpmpWorkflow_IsStoredWithPpmpType()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var service = CreateService(
            context,
            new FakeOrganizationDirectory()
                .AddDepartment(departmentId)
                .AddEmployee(approverId),
            departmentId);

        var created = await service.CreateAsync(
            Request(departmentId, "PPMP Approval", ApprovalType.Ppmp,
                [(approverId, 1)]),
            actorId);

        Assert.Equal(ApprovalType.Ppmp, created.ApprovalType);
        Assert.True(created.IsActive);

        var audit = Assert.Single(context.ApprovalAuditLogs);
        Assert.Equal(ApprovalType.Ppmp, audit.ApprovalType);

        var ppmpOnly = await service.GetByDepartmentAsync(
            departmentId, ApprovalType.Ppmp);
        var requisitionOnly = await service.GetByDepartmentAsync(
            departmentId, ApprovalType.Requisition);

        Assert.Equal(created.Id, Assert.Single(ppmpOnly).Id);
        Assert.Empty(requisitionOnly);
    }

    [Fact]
    public async Task CreateAsync_SameNameForDifferentTypes_IsAllowed()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var service = CreateService(
            context,
            new FakeOrganizationDirectory()
                .AddDepartment(departmentId)
                .AddEmployee(approverId),
            departmentId);

        var requisition = await service.CreateAsync(
            Request(departmentId, "Department Approval", ApprovalType.Requisition,
                [(approverId, 1)]),
            actorId);

        var ppmp = await service.CreateAsync(
            Request(departmentId, "Department Approval", ApprovalType.Ppmp,
                [(approverId, 1)]),
            actorId);

        Assert.NotEqual(requisition.Id, ppmp.Id);
        Assert.Equal(ApprovalType.Requisition, requisition.ApprovalType);
        Assert.Equal(ApprovalType.Ppmp, ppmp.ApprovalType);
        Assert.Equal(2, context.DepartmentApprovalWorkflows.Count());
    }

    [Fact]
    public async Task CreateAsync_DuplicateNameWithinSameType_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var service = CreateService(
            context,
            new FakeOrganizationDirectory()
                .AddDepartment(departmentId)
                .AddEmployee(approverId),
            departmentId);

        await service.CreateAsync(
            Request(departmentId, "PPMP Approval", ApprovalType.Ppmp,
                [(approverId, 1)]),
            actorId);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(
                Request(departmentId, "ppmp approval", ApprovalType.Ppmp,
                    [(approverId, 1)]),
                actorId));
    }

    [Fact]
    public async Task CreateAsync_BothTypesRemainActiveAtTheSameTime()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var requisitionApprover = Guid.NewGuid();
        var ppmpApprover = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var repository = new ApprovalsRepository(context);
        var service = CreateService(
            context,
            new FakeOrganizationDirectory()
                .AddDepartment(departmentId)
                .AddEmployee(requisitionApprover)
                .AddEmployee(ppmpApprover),
            departmentId);

        var requisition = await service.CreateAsync(
            Request(departmentId, "Requisition Approval", ApprovalType.Requisition,
                [(requisitionApprover, 1)]),
            actorId);

        var ppmp = await service.CreateAsync(
            Request(departmentId, "PPMP Approval", ApprovalType.Ppmp,
                [(ppmpApprover, 1)]),
            actorId);

        context.ChangeTracker.Clear();

        Assert.True((await repository.GetWorkflowByIdAsync(requisition.Id))!.IsActive);
        Assert.True((await repository.GetWorkflowByIdAsync(ppmp.Id))!.IsActive);

        // Activating a new requisition workflow must leave the PPMP workflow
        // untouched, because activation is scoped by approval type.
        var replacement = await service.CreateAsync(
            Request(departmentId, "Requisition Approval v2",
                ApprovalType.Requisition, [(requisitionApprover, 1)]),
            actorId);

        context.ChangeTracker.Clear();

        Assert.False((await repository.GetWorkflowByIdAsync(requisition.Id))!.IsActive);
        Assert.True((await repository.GetWorkflowByIdAsync(ppmp.Id))!.IsActive);
        Assert.True((await repository.GetWorkflowByIdAsync(replacement.Id))!.IsActive);
    }

    [Fact]
    public async Task UpdateAsync_RenameToNameUsedByOtherType_IsAllowed()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var service = CreateService(
            context,
            new FakeOrganizationDirectory()
                .AddDepartment(departmentId)
                .AddEmployee(approverId),
            departmentId);

        await service.CreateAsync(
            Request(departmentId, "Shared", ApprovalType.Ppmp, [(approverId, 1)]),
            actorId);

        var requisition = await service.CreateAsync(
            Request(departmentId, "Requisition", ApprovalType.Requisition,
                [(approverId, 1)]),
            actorId);

        await service.SetStatusAsync(
            requisition.Id,
            new SetApprovalWorkflowStatusRequest { IsActive = false },
            actorId);

        var updated = await service.UpdateAsync(
            requisition.Id,
            new UpdateApprovalWorkflowRequest
            {
                Name = "Shared",
                Steps = [new ApprovalWorkflowStepRequest
                {
                    ApproverEmployeeId = approverId,
                    SequenceOrder = 1
                }]
            },
            actorId);

        // The same name exists in the PPMP type, which is a different scope.
        Assert.Equal("Shared", updated.Name);
        Assert.Equal(ApprovalType.Requisition, updated.ApprovalType);
        Assert.False(updated.IsActive);
    }

    [Fact]
    public async Task CreateAsync_NonConsecutiveSteps_ThrowsAndSavesNothing()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var service = CreateService(
            context,
            new FakeOrganizationDirectory()
                .AddDepartment(departmentId)
                .AddEmployee(first)
                .AddEmployee(second),
            departmentId);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateAsync(
                Request(departmentId, "PPMP Approval", ApprovalType.Ppmp,
                    [(first, 1), (second, 3)]),
                Guid.NewGuid()));

        Assert.Empty(context.DepartmentApprovalWorkflows);
        Assert.Empty(context.ApprovalAuditLogs);
    }

    /// <summary>
    /// Two requests can both see "no active workflow" and try to activate a
    /// workflow of the same type. The filtered unique index lets only one win;
    /// the loser must surface a conflict instead of persisting a second active
    /// workflow.
    /// </summary>
    [Fact]
    public async Task SetStatusAsync_ActivateLosesConcurrentRace_SurfacesConflict()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(approverId);

        var workflow = new DepartmentApprovalWorkflow(
            departmentId, "Requisition Approval", ApprovalType.Requisition);
        workflow.AddStep(approverId, 1);

        context.DepartmentApprovalWorkflows.Add(workflow);
        await context.SaveChangesAsync();

        var racingRepository = new DelegatingApprovalsRepository(
            new ApprovalsRepository(context))
        {
            // Simulates the database rejecting the insert of a second active
            // row for the same department and approval type.
            SaveOverride = _ => throw new ApprovalConflictException(
                "Another request activated a workflow of this type first.")
        };

        var service = new ApprovalWorkflowService(
            racingRepository,
            directory,
            new FakeApprovalsAccessContextProvider(
                ApprovalsTestAccess.Create(Guid.NewGuid(), departmentId)));

        await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            service.SetStatusAsync(
                workflow.Id,
                new SetApprovalWorkflowStatusRequest { IsActive = true },
                Guid.NewGuid()));

        context.ChangeTracker.Clear();

        var stored = await new ApprovalsRepository(context)
            .GetWorkflowByIdAsync(workflow.Id);

        Assert.NotNull(stored);
        Assert.False(stored!.IsActive);
    }

    private static ApprovalWorkflowService CreateService(
        ApprovalsDbContext context,
        FakeOrganizationDirectory directory,
        Guid departmentId)
    {
        return new ApprovalWorkflowService(
            new ApprovalsRepository(context),
            directory,
            new FakeApprovalsAccessContextProvider(
                ApprovalsTestAccess.Create(Guid.NewGuid(), departmentId)));
    }

    private static CreateApprovalWorkflowRequest Request(
        Guid departmentId,
        string name,
        ApprovalType approvalType,
        (Guid ApproverId, int SequenceOrder)[] steps)
    {
        return new CreateApprovalWorkflowRequest
        {
            DepartmentId = departmentId,
            ApprovalType = approvalType,
            Name = name,
            Steps = steps
                .Select(step => new ApprovalWorkflowStepRequest
                {
                    ApproverEmployeeId = step.ApproverId,
                    SequenceOrder = step.SequenceOrder
                })
                .ToList()
        };
    }
}
