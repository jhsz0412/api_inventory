using Approvals.Application.Exceptions;
using Approvals.Application.Services;
using Approvals.Domain.Entities;
using Approvals.Infrastructure.Persistence;
using Approvals.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Approvals;

public class ApprovalInboxTests
{
    [Fact]
    public async Task GetPendingForEmployeeAsync_ReturnsOnlyCurrentPendingStep()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var firstApproverId = Guid.NewGuid();
        var secondApproverId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();

        var approval = AddApproval(
            context, requisitionId, departmentId,
            (firstApproverId, 1), (secondApproverId, 2));

        await context.SaveChangesAsync();

        var requisitionLookup = new FakeRequisitionLookup()
            .Add(
                requisitionId,
                "REQ-202612-0001",
                departmentId,
                Guid.NewGuid(),
                DateTime.UtcNow.AddDays(-1));

        var directory = new FakeOrganizationDirectory()
            .AddDepartment(departmentId, "Administration");

        var service = new ApprovalInboxService(
            new ApprovalsRepository(context),
            requisitionLookup,
            directory);

        // The second approver must not see a step that is not yet current.
        var secondApproverInbox = await service.GetPendingForEmployeeAsync(
            secondApproverId, 1, 20);

        Assert.Empty(secondApproverInbox.Items);
        Assert.Equal(0, secondApproverInbox.TotalCount);

        var firstApproverInbox = await service.GetPendingForEmployeeAsync(
            firstApproverId, 1, 20);

        var item = Assert.Single(firstApproverInbox.Items);
        Assert.Equal("REQ-202612-0001", item.RequisitionNumber);
        Assert.Equal("Administration", item.DepartmentName);
        Assert.Equal(1, item.CurrentSequenceOrder);
        Assert.Equal(2, item.TotalSteps);
        Assert.Equal("PendingApproval", item.ApprovalStatus);
        Assert.Equal("Submitted", item.RequisitionStatus);
        Assert.Equal("Pending", item.StepStatus.ToString());

        // After the first step is approved, the second step becomes current.
        approval.ApproveCurrentStep(firstApproverId, "Approved");
        await context.SaveChangesAsync();

        Assert.Empty(
            (await service.GetPendingForEmployeeAsync(
                firstApproverId, 1, 20)).Items);

        var second = Assert.Single(
            (await service.GetPendingForEmployeeAsync(
                secondApproverId, 1, 20)).Items);

        Assert.Equal(2, second.CurrentSequenceOrder);
    }

    [Fact]
    public async Task GetPendingForEmployeeAsync_ExcludesCompletedAndRejectedApprovals()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();

        var completed = AddApproval(
            context, Guid.NewGuid(), departmentId, (approverId, 1));
        var rejected = AddApproval(
            context, Guid.NewGuid(), departmentId, (approverId, 1));

        await context.SaveChangesAsync();

        completed.ApproveCurrentStep(approverId);
        rejected.RejectCurrentStep(approverId);
        await context.SaveChangesAsync();

        var service = CreateService(context, departmentId);

        var inbox = await service.GetPendingForEmployeeAsync(
            approverId, 1, 20);

        Assert.Empty(inbox.Items);
        Assert.Equal(0, inbox.TotalCount);
    }

    [Fact]
    public async Task GetPendingForEmployeeAsync_FiltersByDepartment()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var selectedDepartmentId = Guid.NewGuid();
        var otherDepartmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();

        AddApproval(
            context, Guid.NewGuid(), selectedDepartmentId, (approverId, 1));
        AddApproval(
            context, Guid.NewGuid(), otherDepartmentId, (approverId, 1));

        await context.SaveChangesAsync();

        var service = CreateService(context, selectedDepartmentId);

        var inbox = await service.GetPendingForEmployeeAsync(
            approverId, 1, 20, selectedDepartmentId);

        var item = Assert.Single(inbox.Items);
        Assert.Equal(selectedDepartmentId, item.DepartmentId);
        Assert.Equal(1, inbox.TotalCount);
    }

    [Fact]
    public async Task GetPendingForEmployeeAsync_Paginates()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();

        for (var i = 0; i < 3; i++)
        {
            AddApproval(
                context,
                Guid.NewGuid(),
                departmentId,
                (approverId, 1));
        }

        await context.SaveChangesAsync();

        var service = CreateService(context, departmentId);

        var firstPage = await service.GetPendingForEmployeeAsync(
            approverId, 1, 2);

        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(2, firstPage.Items.Count);

        var secondPage = await service.GetPendingForEmployeeAsync(
            approverId, 2, 2);

        Assert.Equal(3, secondPage.TotalCount);
        Assert.Single(secondPage.Items);
    }

    [Fact]
    public async Task GetPendingForEmployeeAsync_InvalidPaging_Throws()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var service = CreateService(context, Guid.NewGuid());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.GetPendingForEmployeeAsync(Guid.NewGuid(), 0, 20));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.GetPendingForEmployeeAsync(Guid.NewGuid(), 1, 0));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.GetPendingForEmployeeAsync(Guid.NewGuid(), 1, 101));
    }

    [Fact]
    public async Task GetPendingForEmployeeAsync_MissingRequisition_UsesApprovalData()
    {
        await using var context = ApprovalsTestContexts.CreateDbContext();

        var departmentId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();

        AddApproval(
            context, requisitionId, departmentId, (approverId, 1));

        await context.SaveChangesAsync();

        var service = CreateService(context, departmentId);

        var item = Assert.Single(
            (await service.GetPendingForEmployeeAsync(
                approverId, 1, 20)).Items);

        Assert.Equal(string.Empty, item.RequisitionNumber);
        Assert.Equal("Unknown", item.RequisitionStatus);
        Assert.Equal(Guid.Empty, item.RequestedByEmployeeId);
    }

    private static ApprovalInboxService CreateService(
        ApprovalsDbContext context,
        Guid departmentId)
    {
        return new ApprovalInboxService(
            new ApprovalsRepository(context),
            new FakeRequisitionLookup(),
            new FakeOrganizationDirectory()
                .AddDepartment(departmentId, "Administration"));
    }

    private static RequisitionApproval AddApproval(
        ApprovalsDbContext context,
        Guid requisitionId,
        Guid departmentId,
        params (Guid ApproverId, int SequenceOrder)[] steps)
    {
        var approval = new RequisitionApproval(
            requisitionId, departmentId, steps);

        context.RequisitionApprovals.Add(approval);

        return approval;
    }
}
