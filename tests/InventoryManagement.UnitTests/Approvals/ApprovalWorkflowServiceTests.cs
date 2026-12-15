using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Workflows;
using Approvals.Application.Services;
using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;
using Approvals.Infrastructure.Persistence;
using Approvals.Infrastructure.Persistence.Repositories;
using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Approvals;

public class ApprovalWorkflowServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_CreatesInactiveWorkflowAndAudit()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var firstApproverId = Guid.NewGuid();
        var secondApproverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(firstApproverId)
            .AddEmployee(secondApproverId);

        var service = CreateService(context, directory, departmentId);

        var result = await service.CreateAsync(
            CreateRequest(departmentId, "Administration Approval", [
                (firstApproverId, 1),
                (secondApproverId, 2)
            ]),
            actorId);

        Assert.False(result.IsActive);
        Assert.Equal("Administration Approval", result.Name);
        Assert.Equal(
            [1, 2],
            result.Steps.Select(x => x.SequenceOrder));

        var audit = await context.ApprovalAuditLogs.SingleAsync();
        Assert.Equal(ApprovalAuditAction.WorkflowCreated, audit.Action);
        Assert.Equal(result.Id, audit.DepartmentApprovalWorkflowId);
        Assert.Equal(departmentId, audit.DepartmentId);
        Assert.Equal(actorId, audit.ActorEmployeeId);
    }

    [Fact]
    public async Task CreateAsync_DuplicateNameIgnoringCase_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(approverId);

        var service = CreateService(context, directory, departmentId);

        await service.CreateAsync(
            CreateRequest(departmentId, "Requisition Approval", [(approverId, 1)]),
            Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(
                CreateRequest(departmentId, "requisition approval", [(approverId, 1)]),
                Guid.NewGuid()));
    }

    [Fact]
    public async Task CreateAsync_MissingApprover_ThrowsArgumentException()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId);

        var service = CreateService(context, directory, departmentId);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateAsync(
                CreateRequest(departmentId, "Workflow", [(Guid.NewGuid(), 1)]),
                Guid.NewGuid()));
    }

    [Fact]
    public async Task CreateAsync_InactiveApprover_ThrowsInvalidOperationException()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(approverId, isActive: false);

        var service = CreateService(context, directory, departmentId);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(
                CreateRequest(departmentId, "Workflow", [(approverId, 1)]),
                Guid.NewGuid()));
    }

    [Fact]
    public async Task CreateAsync_NonConsecutiveOrDuplicateSteps_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(first)
            .AddEmployee(second);

        var service = CreateService(context, directory, departmentId);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateAsync(
                CreateRequest(departmentId, "Non consecutive", [
                    (first, 1),
                    (second, 3)
                ]),
                Guid.NewGuid()));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateAsync(
                CreateRequest(departmentId, "Duplicate approver", [
                    (first, 1),
                    (first, 2)
                ]),
                Guid.NewGuid()));
    }

    [Fact]
    public async Task UpdateAsync_ActiveWorkflow_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(approverId);

        var service = CreateService(context, directory, departmentId);

        var created = await service.CreateAsync(
            CreateRequest(departmentId, "Workflow", [(approverId, 1)]),
            Guid.NewGuid());

        await service.SetStatusAsync(
            created.Id,
            new SetApprovalWorkflowStatusRequest { IsActive = true },
            Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateAsync(
                created.Id,
                new UpdateApprovalWorkflowRequest
                {
                    Name = "Renamed",
                    Steps = [Step(approverId, 1)]
                },
                Guid.NewGuid()));
    }

    [Fact]
    public async Task UpdateAsync_DuplicateNameForDepartment_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(approverId);

        var service = CreateService(context, directory, departmentId);

        await service.CreateAsync(
            CreateRequest(departmentId, "First", [(approverId, 1)]),
            Guid.NewGuid());

        var second = await service.CreateAsync(
            CreateRequest(departmentId, "Second", [(approverId, 1)]),
            Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateAsync(
                second.Id,
                new UpdateApprovalWorkflowRequest
                {
                    Name = "first",
                    Steps = [Step(approverId, 1)]
                },
                Guid.NewGuid()));
    }

    [Fact]
    public async Task SetStatusAsync_Activate_DeactivatesOtherWorkflow()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var firstApprover = Guid.NewGuid();
        var secondApprover = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(firstApprover)
            .AddEmployee(secondApprover);

        var repository = new ApprovalsRepository(context);
        var service = new ApprovalWorkflowService(
            repository,
            directory,
            new FakeApprovalsAccessContextProvider(
                ApprovalsTestAccess.Create(Guid.NewGuid(), departmentId)));

        var first = await service.CreateAsync(
            CreateRequest(departmentId, "First", [(firstApprover, 1)]),
            Guid.NewGuid());

        var second = await service.CreateAsync(
            CreateRequest(departmentId, "Second", [(secondApprover, 1)]),
            Guid.NewGuid());

        await service.SetStatusAsync(
            first.Id,
            new SetApprovalWorkflowStatusRequest { IsActive = true },
            Guid.NewGuid());

        await service.SetStatusAsync(
            second.Id,
            new SetApprovalWorkflowStatusRequest { IsActive = true },
            Guid.NewGuid());

        context.ChangeTracker.Clear();

        var reloadedFirst = await repository.GetWorkflowByIdAsync(first.Id);
        var reloadedSecond = await repository.GetWorkflowByIdAsync(second.Id);

        Assert.NotNull(reloadedFirst);
        Assert.NotNull(reloadedSecond);
        Assert.False(reloadedFirst!.IsActive);
        Assert.True(reloadedSecond!.IsActive);

        var activated = await context.ApprovalAuditLogs.SingleAsync(x =>
            x.DepartmentApprovalWorkflowId == second.Id &&
            x.Action == ApprovalAuditAction.WorkflowActivated);

        var deactivated = await context.ApprovalAuditLogs.SingleAsync(x =>
            x.DepartmentApprovalWorkflowId == first.Id &&
            x.Action == ApprovalAuditAction.WorkflowDeactivated);

        Assert.Equal("Inactive", activated.PreviousStatus);
        Assert.Equal("Active", activated.NewStatus);
        Assert.Equal("Active", deactivated.PreviousStatus);
        Assert.Equal("Inactive", deactivated.NewStatus);
    }

    [Fact]
    public async Task SetStatusAsync_ApproverBecameInactive_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(approverId);

        var service = CreateService(context, directory, departmentId);

        var created = await service.CreateAsync(
            CreateRequest(departmentId, "Workflow", [(approverId, 1)]),
            Guid.NewGuid());

        directory.Employees[approverId] =
            new ApprovalEmployeeInfo(
                approverId,
                "EMP-0001",
                "Inactive",
                null,
                "Approver",
                false);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SetStatusAsync(
                created.Id,
                new SetApprovalWorkflowStatusRequest { IsActive = true },
                Guid.NewGuid()));
    }

    [Fact]
    public async Task CreateAsync_InactiveDepartment_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId, isActive: false)
            .AddEmployee(approverId);

        var service = CreateService(context, directory, departmentId);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(
                CreateRequest(departmentId, "Workflow", [(approverId, 1)]),
                Guid.NewGuid()));
    }

    [Fact]
    public async Task SetStatusAsync_Deactivate_RecordsAuditAndPreservesWorkflow()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(approverId);

        var service = CreateService(context, directory, departmentId);

        var created = await service.CreateAsync(
            CreateRequest(departmentId, "Workflow", [(approverId, 1)]),
            Guid.NewGuid());

        await service.SetStatusAsync(
            created.Id,
            new SetApprovalWorkflowStatusRequest { IsActive = true },
            Guid.NewGuid());

        var deactivated = await service.SetStatusAsync(
            created.Id,
            new SetApprovalWorkflowStatusRequest { IsActive = false },
            Guid.NewGuid());

        Assert.False(deactivated.IsActive);
        Assert.Equal(1, await context.DepartmentApprovalWorkflows.CountAsync());
        Assert.True(await context.ApprovalAuditLogs.AnyAsync(x =>
            x.DepartmentApprovalWorkflowId == created.Id &&
            x.Action == ApprovalAuditAction.WorkflowDeactivated));
    }

    [Fact]
    public async Task CreateAsync_GlobalReadWithoutManagementScope_DeniesCrossDepartmentCreate()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var otherDepartmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddDepartment(otherDepartmentId)
            .AddEmployee(approverId);

        var service = new ApprovalWorkflowService(
            new ApprovalsRepository(context),
            directory,
            new FakeApprovalsAccessContextProvider(
                ApprovalsTestAccess.Create(
                    actorId,
                    departmentId,
                    AccessPermissions.DataGlobalRead)));

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.CreateAsync(
                CreateRequest(otherDepartmentId, "Other Department Workflow",
                    [(approverId, 1)]),
                actorId));

        Assert.Equal(0, await context.DepartmentApprovalWorkflows.CountAsync());
    }

    [Fact]
    public async Task UpdateAsync_GlobalReadWithoutManagementScope_DeniesCrossDepartmentUpdate()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var otherDepartmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddDepartment(otherDepartmentId)
            .AddEmployee(approverId);

        var otherService = CreateService(context, directory, otherDepartmentId);
        var otherCreated = await otherService.CreateAsync(
            CreateRequest(otherDepartmentId, "Other Workflow", [(approverId, 1)]),
            actorId);

        var service = new ApprovalWorkflowService(
            new ApprovalsRepository(context),
            directory,
            new FakeApprovalsAccessContextProvider(
                ApprovalsTestAccess.Create(
                    actorId,
                    departmentId,
                    AccessPermissions.DataGlobalRead)));

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.UpdateAsync(
                otherCreated.Id,
                new UpdateApprovalWorkflowRequest
                {
                    Name = "Renamed",
                    Steps = [Step(approverId, 1)]
                },
                actorId));
    }

    [Fact]
    public async Task SetStatusAsync_GlobalReadWithoutManagementScope_DeniesCrossDepartmentChange()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var otherDepartmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddDepartment(otherDepartmentId)
            .AddEmployee(approverId);

        var otherService = CreateService(context, directory, otherDepartmentId);
        var otherCreated = await otherService.CreateAsync(
            CreateRequest(otherDepartmentId, "Other Workflow", [(approverId, 1)]),
            actorId);

        var service = new ApprovalWorkflowService(
            new ApprovalsRepository(context),
            directory,
            new FakeApprovalsAccessContextProvider(
                ApprovalsTestAccess.Create(
                    actorId,
                    departmentId,
                    AccessPermissions.DataGlobalRead)));

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.SetStatusAsync(
                otherCreated.Id,
                new SetApprovalWorkflowStatusRequest { IsActive = true },
                actorId));
    }

    [Fact]
    public async Task GetByIdAsync_GlobalReadWithoutManagementScope_CanStillReadOtherDepartment()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var otherDepartmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddDepartment(otherDepartmentId)
            .AddEmployee(approverId);

        var otherService = CreateService(context, directory, otherDepartmentId);
        var otherCreated = await otherService.CreateAsync(
            CreateRequest(otherDepartmentId, "Other Workflow", [(approverId, 1)]),
            actorId);

        var service = new ApprovalWorkflowService(
            new ApprovalsRepository(context),
            directory,
            new FakeApprovalsAccessContextProvider(
                ApprovalsTestAccess.Create(
                    actorId,
                    departmentId,
                    AccessPermissions.DataGlobalRead)));

        // Global read still widens visibility across departments.
        var result = await service.GetByIdAsync(otherCreated.Id);

        Assert.NotNull(result);
        Assert.Equal(otherDepartmentId, result!.DepartmentId);
    }

    [Fact]
    public async Task CreateAsync_OtherDepartment_ThrowsAuthorizationException()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var otherDepartmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddDepartment(otherDepartmentId)
            .AddEmployee(approverId);

        var service = CreateService(context, directory, departmentId);

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.CreateAsync(
                CreateRequest(otherDepartmentId, "Other Department Workflow",
                    [(approverId, 1)]),
                actorId));
    }

    [Fact]
    public async Task UpdateAsync_OtherDepartment_ThrowsAuthorizationException()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var otherDepartmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddDepartment(otherDepartmentId)
            .AddEmployee(approverId);

        var service = CreateService(context, directory, departmentId);

        var created = await service.CreateAsync(
            CreateRequest(departmentId, "Workflow", [(approverId, 1)]),
            actorId);

        var otherService = CreateService(context, directory, otherDepartmentId);
        var otherCreated = await otherService.CreateAsync(
            CreateRequest(otherDepartmentId, "Other Workflow", [(approverId, 1)]),
            actorId);

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.UpdateAsync(
                otherCreated.Id,
                new UpdateApprovalWorkflowRequest
                {
                    Name = "Renamed",
                    Steps = [Step(approverId, 1)]
                },
                actorId));
    }

    [Fact]
    public async Task SetStatusAsync_OtherDepartment_ThrowsAuthorizationException()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var otherDepartmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddDepartment(otherDepartmentId)
            .AddEmployee(approverId);

        var service = CreateService(context, directory, departmentId);

        var created = await service.CreateAsync(
            CreateRequest(departmentId, "Workflow", [(approverId, 1)]),
            actorId);

        var otherService = CreateService(context, directory, otherDepartmentId);
        var otherCreated = await otherService.CreateAsync(
            CreateRequest(otherDepartmentId, "Other Workflow", [(approverId, 1)]),
            actorId);

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.SetStatusAsync(
                otherCreated.Id,
                new SetApprovalWorkflowStatusRequest { IsActive = true },
                actorId));
    }

    [Fact]
    public async Task CreateAsync_MissingAccessContext_ThrowsAuthorizationException()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(approverId);

        var service = new ApprovalWorkflowService(
            new ApprovalsRepository(context),
            directory,
            new FakeApprovalsAccessContextProvider(null));

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.CreateAsync(
                CreateRequest(departmentId, "Workflow", [(approverId, 1)]),
                actorId));
    }

    [Fact]
    public async Task CreateAsync_MissingDepartment_ThrowsAuthorizationException()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(approverId);

        var service = new ApprovalWorkflowService(
            new ApprovalsRepository(context),
            directory,
            new FakeApprovalsAccessContextProvider(
                ApprovalsTestAccess.Create(actorId, null)));

        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() =>
            service.CreateAsync(
                CreateRequest(departmentId, "Workflow", [(approverId, 1)]),
                actorId));
    }

    private static ApprovalWorkflowService CreateService(
        ApprovalsDbContext context,
        FakeOrganizationDirectory directory,
        Guid? departmentId = null)
    {
        return new ApprovalWorkflowService(
            new ApprovalsRepository(context),
            directory,
            new FakeApprovalsAccessContextProvider(
                departmentId is null
                    ? null
                    : ApprovalsTestAccess.Create(Guid.NewGuid(), departmentId.Value)));
    }

    private static CreateApprovalWorkflowRequest CreateRequest(
        Guid departmentId,
        string name,
        (Guid ApproverId, int SequenceOrder)[] steps)
    {
        return new CreateApprovalWorkflowRequest
        {
            DepartmentId = departmentId,
            Name = name,
            Steps = steps.Select(x => Step(x.ApproverId, x.SequenceOrder)).ToList()
        };
    }

    private static ApprovalWorkflowStepRequest Step(
        Guid approverId,
        int sequenceOrder)
    {
        return new ApprovalWorkflowStepRequest
        {
            ApproverEmployeeId = approverId,
            SequenceOrder = sequenceOrder
        };
    }
}
