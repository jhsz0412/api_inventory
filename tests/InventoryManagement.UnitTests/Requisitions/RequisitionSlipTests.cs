using Approvals.Domain.Entities;
using Approvals.Infrastructure.Persistence;
using Fulfillment.Domain.Entities;
using Fulfillment.Infrastructure.Persistence;
using Fulfillment.Infrastructure.Persistence.Repositories;
using Inventory.Infrastructure.Persistence;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Requisitions;

public class RequisitionSlipTests
{
    private static DbContextOptions<T> Options<T>() where T : DbContext =>
        new DbContextOptionsBuilder<T>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    [Fact]
    public async Task SlipUsesCompletedDecisionsAndActualReceipt()
    {
        await using var app = await RequisitionTestApp.CreateAsync();
        var draft = await app.CreateDraftAsync(app.ReceivingEmployeeId);
        await using var approvals = new ApprovalsDbContext(Options<ApprovalsDbContext>());
        await using var inventory = new InventoryDbContext(Options<InventoryDbContext>());
        await using var organization = new OrganizationDbContext(Options<OrganizationDbContext>());
        await using var fulfillment = new FulfillmentDbContext(Options<FulfillmentDbContext>());
        var position = new Position("ENG", "Engineer");
        var first = new Employee("E1", "First", "Approver", app.DepartmentId, position.Id);
        var second = new Employee("E2", "Second", "Approver", app.DepartmentId);
        first.SetSignatureImage([1, 2, 3], "image/png");
        organization.AddRange(position, first, second);
        await organization.SaveChangesAsync();
        var workflow = new RequisitionApproval(draft.Id, app.DepartmentId, [(first.Id, 1), (second.Id, 2)]);
        workflow.ApproveCurrentStep(first.Id, null);
        approvals.Add(workflow);
        await approvals.SaveChangesAsync();
        var receiving = new ReceivingRepository(fulfillment);
        var query = new RequisitionSlipQuery(app.Service, approvals, inventory, organization, receiving, app.Db);
        var slip = await query.GetAsync(draft.Id, default);
        Assert.NotNull(slip);
        Assert.Equal(draft.RequestedBy!.FullName, slip.RequestedBy?.Name);
        Assert.Equal("First Approver", slip.ApprovedBy?.Name);
        Assert.Equal("Engineer", slip.ApprovedBy?.Designation);
        Assert.Equal("data:image/png;base64,AQID", slip.ApprovedBy?.Signature);
        Assert.Null(slip.IssuedBy);
        Assert.Empty(slip.ReceivedBy);

        workflow.ApproveCurrentStep(second.Id, null);
        await approvals.SaveChangesAsync();
        var receipt = new DeliveryReceipt {
            RequestId = Guid.NewGuid(), DeliveryId = Guid.NewGuid(), RequisitionId = draft.Id,
            IssuanceId = Guid.NewGuid(), RecordedByEmployeeId = first.Id, ReceivedByEmployeeId = second.Id,
            ReceiverDepartmentId = app.DepartmentId, ReceiverName = "Actual Receiver", ReceiverDepartment = "Office",
            PreviousStatus = "Dispatched", NewStatus = "Received",
            Lines = [new() { DeliveryItemId = Guid.NewGuid(), IssuanceItemId = Guid.NewGuid(),
                RequisitionItemId = Guid.NewGuid(), QuantityReceived = 1 }]
        };
        receiving.Add(receipt);
        await receiving.SaveChangesAsync(default);
        slip = await query.GetAsync(draft.Id, default);
        Assert.Equal("Second Approver", slip!.IssuedBy?.Name);
        Assert.Equal("Actual Receiver", Assert.Single(slip.ReceivedBy).Name);

        var hidden = new RequisitionSlipQuery(app.CreateService(null), approvals, inventory, organization, receiving, app.Db);
        Assert.Null(await hidden.GetAsync(draft.Id, default));
    }
}
