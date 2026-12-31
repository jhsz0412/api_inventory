using Approvals.Domain.Entities;
using Organization.Domain.Entities;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace InventoryManagement.UnitTests.Analytics;

public class RequisitionAnalyticsTests
{
    [Fact]
    public async Task RequisitionAnalytics_ComputesCountsRateApprovalTimeAndBreakdowns()
    {
        await using var harness = AnalyticsTestHarness.Create();

        var departmentA = new Department("ACC", "Accounting");
        var departmentB = new Department("ENG", "Engineering");
        harness.Organization.Departments.AddRange(departmentA, departmentB);

        var category = harness.CreateCategory("Office");
        var unit = harness.CreateUnit("PCS", "Piece");
        var item = harness.CreateItem(category, unit, "Ballpen");

        await AddRequisitionAsync(
            harness,
            departmentA.Id,
            RequisitionStatus.Submitted,
            2m,
            item.Id);
        var approved = await AddRequisitionAsync(
            harness,
            departmentA.Id,
            RequisitionStatus.Approved,
            3m,
            item.Id);
        var rejected = await AddRequisitionAsync(
            harness,
            departmentB.Id,
            RequisitionStatus.Rejected,
            1m,
            item.Id);
        await AddRequisitionAsync(
            harness,
            departmentB.Id,
            RequisitionStatus.Cancelled,
            1m,
            item.Id);
        await AddRequisitionAsync(
            harness,
            departmentB.Id,
            RequisitionStatus.Fulfilled,
            4m,
            item.Id);

        var approval = new RequisitionApproval(
            approved,
            departmentA.Id,
            [(Guid.NewGuid(), 1)]);
        harness.Approvals.RequisitionApprovals.Add(approval);
        harness.Approvals.Entry(approval)
            .Property(existing => existing.IsCompleted)
            .CurrentValue = true;
        harness.Approvals.Entry(approval)
            .Property(existing => existing.StartedAtUtc)
            .CurrentValue = DateTime.UtcNow.AddHours(-5);
        harness.Approvals.Entry(approval)
            .Property(existing => existing.CompletedAtUtc)
            .CurrentValue = DateTime.UtcNow;

        await harness.SaveInventoryAsync();
        await harness.Requisitions.SaveChangesAsync();
        await harness.Organization.SaveChangesAsync();
        await harness.Approvals.SaveChangesAsync();

        var repository = harness.CreateRepository();
        var result = await repository.GetRequisitionsAsync(
            AnalyticsTestHarness.Scope());

        Assert.Equal(5, result.TotalSubmitted);
        Assert.Equal(2, result.Approved);
        Assert.Equal(1, result.Rejected);
        Assert.Equal(1, result.Pending);
        Assert.Equal(1, result.Cancelled);
        Assert.Equal(66.67m, result.ApprovalRate);
        Assert.Equal(1, result.ApprovalSampleCount);
        Assert.NotNull(result.AverageApprovalHours);
        Assert.True(result.AverageApprovalHours >= 4.9 && result.AverageApprovalHours <= 5.1);

        Assert.True(result.DepartmentComparisonAvailable);
        Assert.Equal(2, result.DepartmentComparison.Count);
        var topDepartment = result.DepartmentComparison.First();
        Assert.Equal(departmentB.Id, topDepartment.DepartmentId);
        Assert.Equal(3, topDepartment.Count);

        var topItem = Assert.Single(result.TopRequestedItems);
        Assert.Equal(item.Id, topItem.InventoryItemId);
        Assert.Equal(11m, topItem.QuantityRequested);
        Assert.Equal("Ballpen", topItem.ItemName);
    }

    [Fact]
    public async Task RequisitionAnalytics_ScopesToDepartmentAndHidesComparison()
    {
        await using var harness = AnalyticsTestHarness.Create();

        var departmentA = new Department("ACC", "Accounting");
        var departmentB = new Department("ENG", "Engineering");
        harness.Organization.Departments.AddRange(departmentA, departmentB);

        var category = harness.CreateCategory("Office");
        var unit = harness.CreateUnit("PCS", "Piece");
        var item = harness.CreateItem(category, unit, "Ballpen");

        await AddRequisitionAsync(
            harness,
            departmentA.Id,
            RequisitionStatus.Submitted,
            2m,
            item.Id);
        await AddRequisitionAsync(
            harness,
            departmentB.Id,
            RequisitionStatus.Submitted,
            2m,
            item.Id);

        await harness.SaveInventoryAsync();
        await harness.Requisitions.SaveChangesAsync();
        await harness.Organization.SaveChangesAsync();

        var repository = harness.CreateRepository();
        var result = await repository.GetRequisitionsAsync(
            AnalyticsTestHarness.Scope(
                departmentId: departmentA.Id,
                isGlobal: false,
                includeAllForOperations: false));

        Assert.Equal(1, result.TotalSubmitted);
        Assert.False(result.DepartmentComparisonAvailable);
        Assert.Empty(result.DepartmentComparison);
    }

    private static async Task<Guid> AddRequisitionAsync(
        AnalyticsTestHarness harness,
        Guid departmentId,
        RequisitionStatus status,
        decimal quantity,
        Guid inventoryItemId)
    {
        var sequence = harness.Requisitions.Requisitions.Count() + 1;
        var requisition = new Requisition(
            Guid.NewGuid(),
            departmentId,
            Guid.NewGuid(),
            "Office supplies");
        requisition.AssignRequisitionNumber($"CS-26-12-{sequence:000}");
        requisition.AddItem(new RequisitionItem(
            requisition.Id,
            Guid.NewGuid(),
            inventoryItemId,
            quantity,
            10m));

        harness.Requisitions.Requisitions.Add(requisition);
        harness.Requisitions.Entry(requisition)
            .Property(existing => existing.Status)
            .CurrentValue = status;
        harness.Requisitions.Entry(requisition)
            .Property(existing => existing.RequestedAtUtc)
            .CurrentValue = DateTime.UtcNow.AddHours(-2);

        await Task.CompletedTask;
        return requisition.Id;
    }
}
