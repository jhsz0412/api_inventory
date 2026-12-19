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
    public async Task CreateAsync_ValidRequest_CreatesActiveWorkflowAndAudit()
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

        // Creating a workflow activates it, because a department that has just
        // configured a workflow expects it to be in effect immediately.
        Assert.True(result.IsActive);
        Assert.Equal(ApprovalType.Requisition, result.ApprovalType);
        Assert.Equal("Administration Approval", result.Name);
        Assert.Equal(
            [1, 2],
            result.Steps.Select(x => x.SequenceOrder));

        var audit = await context.ApprovalAuditLogs.SingleAsync();
        Assert.Equal(ApprovalAuditAction.WorkflowCreated, audit.Action);
        Assert.Equal(result.Id, audit.DepartmentApprovalWorkflowId);
        Assert.Equal(departmentId, audit.DepartmentId);
        Assert.Equal(actorId, audit.ActorEmployeeId);
        Assert.Equal(ApprovalType.Requisition, audit.ApprovalType);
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

        // An active workflow cannot be edited, so deactivate it first.
        await service.SetStatusAsync(
            second.Id,
            new SetApprovalWorkflowStatusRequest { IsActive = false },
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
    public async Task UpdateAsync_InactiveWorkflow_ReplacesStepsAndKeepsInactive()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var firstApprover = Guid.NewGuid();
        var secondApprover = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId)
            .AddEmployee(firstApprover)
            .AddEmployee(secondApprover);

        var service = CreateService(context, directory, departmentId);

        var created = await service.CreateAsync(
            CreateRequest(departmentId, "Workflow", [(firstApprover, 1)]),
            Guid.NewGuid());

        await service.SetStatusAsync(
            created.Id,
            new SetApprovalWorkflowStatusRequest { IsActive = false },
            Guid.NewGuid());

        var updated = await service.UpdateAsync(
            created.Id,
            new UpdateApprovalWorkflowRequest
            {
                Name = "Workflow v2",
                Steps = [Step(secondApprover, 1), Step(firstApprover, 2)]
            },
            Guid.NewGuid());

        Assert.Equal("Workflow v2", updated.Name);
        Assert.False(updated.IsActive);
        Assert.Equal(
            [secondApprover, firstApprover],
            updated.Steps
                .OrderBy(x => x.SequenceOrder)
                .Select(x => x.ApproverEmployeeId));

        context.ChangeTracker.Clear();

        var reloaded = await new ApprovalsRepository(context)
            .GetWorkflowByIdAsync(created.Id);

        Assert.NotNull(reloaded);
        Assert.Equal(
            [secondApprover, firstApprover],
            reloaded!.Steps
                .OrderBy(x => x.SequenceOrder)
                .Select(x => x.ApproverEmployeeId));

        Assert.True(await context.ApprovalAuditLogs.AnyAsync(x =>
            x.DepartmentApprovalWorkflowId == created.Id &&
            x.Action == ApprovalAuditAction.WorkflowUpdated));
    }

    [Fact]
    public async Task SetStatusAsync_Activate_DeactivatesOtherWorkflowOfSameType()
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

        // Creating the second workflow already activated it and deactivated
        // the first one, because both are requisition workflows.
        var second = await service.CreateAsync(
            CreateRequest(departmentId, "Second", [(secondApprover, 1)]),
            Guid.NewGuid());

        context.ChangeTracker.Clear();

        Assert.False((await repository.GetWorkflowByIdAsync(first.Id))!.IsActive);
        Assert.True((await repository.GetWorkflowByIdAsync(second.Id))!.IsActive);

        // Re-activating the first workflow must deactivate the second one.
        await service.SetStatusAsync(
            first.Id,
            new SetApprovalWorkflowStatusRequest { IsActive = true },
            Guid.NewGuid());

        context.ChangeTracker.Clear();

        var reloadedFirst = await repository.GetWorkflowByIdAsync(first.Id);
        var reloadedSecond = await repository.GetWorkflowByIdAsync(second.Id);

        Assert.NotNull(reloadedFirst);
        Assert.NotNull(reloadedSecond);
        Assert.True(reloadedFirst!.IsActive);
        Assert.False(reloadedSecond!.IsActive);

        var activated = await context.ApprovalAuditLogs
            .Where(x =>
                x.DepartmentApprovalWorkflowId == first.Id &&
                x.Action == ApprovalAuditAction.WorkflowActivated)
            .OrderByDescending(x => x.OccurredAtUtc)
            .FirstAsync();

        var deactivated = await context.ApprovalAuditLogs
            .Where(x =>
                x.DepartmentApprovalWorkflowId == second.Id &&
                x.Action == ApprovalAuditAction.WorkflowDeactivated)
            .OrderByDescending(x => x.OccurredAtUtc)
            .FirstAsync();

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

        await service.SetStatusAsync(
            created.Id,
            new SetApprovalWorkflowStatusRequest { IsActive = false },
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
    public async Task InactiveProcessingDepartment_DoesNotGrantOrganizationWorkflowManagement()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();
        var departmentId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var employeeId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId, isActive: false, isProcessingDepartment: true)
            .AddDepartment(targetId)
            .AddEmployee(employeeId);
        var service = new ApprovalWorkflowService(new ApprovalsRepository(context), directory,
            new FakeApprovalsAccessContextProvider(new AccessContext(Guid.NewGuid(), employeeId, departmentId,
                ["approvals.workflows.read", "approvals.workflows.manage", AccessPermissions.DataGlobalRead])));

        Assert.False((await service.GetDepartmentOptionsAsync()).Single(option => option.Id == targetId).CanManage);
        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() => service.CreateAsync(
            CreateRequest(targetId, "Another department", [(employeeId, 1)]), employeeId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OrganizationWorkflowManager_CanManageAndAuditAnotherDepartmentsWorkflow(bool isAdmin)
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();
        var departmentId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId, isProcessingDepartment: !isAdmin)
            .AddDepartment(targetId)
            .AddEmployee(approverId);
        var access = new FakeApprovalsAccessContextProvider(new AccessContext(Guid.NewGuid(), actorId, departmentId,
            ["approvals.workflows.read", "approvals.workflows.manage"], isSystemAdministrator: isAdmin));
        var repo = new ApprovalsRepository(context);
        var service = new ApprovalWorkflowService(repo, directory, access);
        var audit = new ApprovalAuditService(repo, directory, access);

        Assert.All(await service.GetDepartmentOptionsAsync(), option => Assert.True(option.CanManage));
        Assert.Equal(approverId, Assert.Single(await service.GetApproverOptionsAsync()).Id);
        var created = await service.CreateAsync(CreateRequest(targetId, "Approver chain", [(approverId, 1)]), actorId);
        Assert.True(created.IsActive);
        Assert.Equal(created.Id, Assert.Single(await service.GetByDepartmentAsync(targetId)).Id);
        Assert.Equal(targetId, (await service.GetByIdAsync(created.Id))!.DepartmentId);
        Assert.False((await service.SetStatusAsync(
            created.Id, new SetApprovalWorkflowStatusRequest { IsActive = false }, actorId)).IsActive);
        var edited = await service.UpdateAsync(created.Id, new UpdateApprovalWorkflowRequest
        {
            Name = "Updated chain",
            Steps = [Step(approverId, 1)]
        }, actorId);
        Assert.Equal("Updated chain", edited.Name);
        Assert.True((await service.SetStatusAsync(
            created.Id, new SetApprovalWorkflowStatusRequest { IsActive = true }, actorId)).IsActive);
        Assert.Contains(await audit.GetByWorkflowIdAsync(created.Id),
            entry => entry.Action == ApprovalAuditAction.WorkflowDeactivated);

        var readOnlyService = new ApprovalWorkflowService(repo, directory,
            new FakeApprovalsAccessContextProvider(new AccessContext(Guid.NewGuid(), actorId, departmentId,
                ["approvals.workflows.read"], isSystemAdministrator: isAdmin)));
        Assert.False((await readOnlyService.GetDepartmentOptionsAsync()).Single(option => option.Id == targetId).CanManage);
        Assert.Empty(await readOnlyService.GetApproverOptionsAsync());
        await Assert.ThrowsAsync<ApprovalAuthorizationException>(() => readOnlyService.SetStatusAsync(
            created.Id, new SetApprovalWorkflowStatusRequest { IsActive = false }, actorId));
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
