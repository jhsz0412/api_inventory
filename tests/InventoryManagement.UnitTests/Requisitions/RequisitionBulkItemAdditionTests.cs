using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Application.Services;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Requisitions;

public class RequisitionBulkItemAdditionTests
{
    [Fact]
    public async Task AddItemsAsync_DraftRequisition_AddsAllItems()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var draft = await app.CreateDraftAsync();
        var first = AddAllocation(app, quantity: 10m, unitCost: 5m);
        var second = AddAllocation(app, quantity: 4m, unitCost: 2m);
        var service = CreateService(app);

        // Act
        var result = await service.AddItemsAsync(
            draft.Id,
            new AddRequisitionItemsRequest(
            [
                new AddRequisitionItemRequest(
                    first.PpmpItemId, first.InventoryItemId, 2m, "First note"),
                new AddRequisitionItemRequest(
                    second.PpmpItemId, second.InventoryItemId, 1m, null),
            ]));

        // Assert
        Assert.NotNull(result);
        Assert.Equal(2, result.Items.Count());
        var stored = await ReadRequisitionAsync(app, draft.Id);
        Assert.Equal(2, stored.Items.Count);
        Assert.Contains(stored.Items, item =>
            item.PPMPItemId == first.PpmpItemId &&
            item.QuantityRequested == 2m &&
            item.EstimatedUnitCost == 5m &&
            item.Notes == "First note");
    }

    [Fact]
    public async Task AddItemsAsync_SecondItemExceedsAllocation_SavesNothing()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var draft = await app.CreateDraftAsync();
        var first = AddAllocation(app, quantity: 10m, unitCost: 1m);
        var second = AddAllocation(app, quantity: 2m, unitCost: 1m);
        var service = CreateService(app);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AddItemsAsync(
                draft.Id,
                new AddRequisitionItemsRequest(
                [
                    new AddRequisitionItemRequest(
                        first.PpmpItemId, first.InventoryItemId, 1m, null),
                    new AddRequisitionItemRequest(
                        second.PpmpItemId, second.InventoryItemId, 3m, null),
                ])));

        Assert.Contains("Insufficient PPMP allocation", exception.Message);
        var stored = await ReadRequisitionAsync(app, draft.Id);
        Assert.Empty(stored.Items);
        Assert.Empty(await app.Db.RequisitionItems.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task AddItemsAsync_DuplicatePpmpItem_IsRejected()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var draft = await app.CreateDraftAsync();
        var allocation = AddAllocation(app);
        var service = CreateService(app);

        // Act and assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.AddItemsAsync(
                draft.Id,
                new AddRequisitionItemsRequest(
                [
                    new AddRequisitionItemRequest(
                        allocation.PpmpItemId,
                        allocation.InventoryItemId,
                        1m,
                        null),
                    new AddRequisitionItemRequest(
                        allocation.PpmpItemId,
                        allocation.InventoryItemId,
                        2m,
                        null),
                ])));

        Assert.Contains("PPMP item", exception.Message);
        var stored = await ReadRequisitionAsync(app, draft.Id);
        Assert.Empty(stored.Items);
    }

    [Fact]
    public async Task AddItemsAsync_EmptyRequest_IsRejected()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var draft = await app.CreateDraftAsync();
        var service = CreateService(app);

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.AddItemsAsync(
                draft.Id,
                new AddRequisitionItemsRequest([])));
    }

    [Fact]
    public async Task AddItemsAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var draft = await app.CreateDraftAsync();
        var allocation = AddAllocation(app);
        var service = CreateService(app, departmentId: Guid.NewGuid());

        // Act
        var result = await service.AddItemsAsync(
            draft.Id,
            new AddRequisitionItemsRequest(
            [
                new AddRequisitionItemRequest(
                    allocation.PpmpItemId,
                    allocation.InventoryItemId,
                    1m,
                    null),
            ]));

        // Assert
        Assert.Null(result);
        var stored = await ReadRequisitionAsync(app, draft.Id);
        Assert.Empty(stored.Items);
    }

    private sealed record Allocation(Guid PpmpItemId, Guid InventoryItemId);

    private static Allocation AddAllocation(
        RequisitionTestApp app,
        decimal quantity = 10m,
        decimal unitCost = 1m)
    {
        var inventoryItemId = Guid.NewGuid();
        var ppmpItemId = Guid.NewGuid();

        app.Inventory.Items[inventoryItemId] = new RequisitionInventoryItem(
            $"ITEM-{inventoryItemId:N}",
            $"STOCK-{inventoryItemId:N}",
            "Test item",
            "pc",
            "Piece",
            IsActive: true);

        app.Ppmp.PpmpItems[ppmpItemId] = new RequisitionPpmpItem(
            ppmpItemId,
            Guid.NewGuid(),
            app.FiscalYearId,
            app.DepartmentId,
            "Approved",
            FiscalYearIsOpen: true,
            inventoryItemId,
            unitCost,
            quantity,
            0m,
            0m,
            quantity * unitCost,
            0m,
            0m);

        return new Allocation(ppmpItemId, inventoryItemId);
    }

    private static RequisitionService CreateService(
        RequisitionTestApp app,
        Guid? departmentId = null)
    {
        return new RequisitionService(
            new InMemoryRequisitionRepository(
                new RequisitionRepository(app.Db)),
            app.Inventory,
            app.Ppmp,
            app.Organization,
            app.Approvals,
            new FakeAccessContextProvider(
                new AccessContext(
                    Guid.NewGuid(),
                    app.RequesterId,
                    departmentId ?? app.DepartmentId,
                    [])));
    }

    private static async Task<Requisition> ReadRequisitionAsync(
        RequisitionTestApp app,
        Guid id)
    {
        return await app.Db.Requisitions
            .Include(requisition => requisition.Items)
            .AsNoTracking()
            .SingleAsync(requisition => requisition.Id == id);
    }

    /// <summary>
    /// In-memory test double for the SQL Server application-lock transaction.
    /// The operation runs directly because InMemory has no transactions.
    /// </summary>
    private sealed class InMemoryRequisitionRepository(
        RequisitionRepository inner) : IRequisitionRepository
    {
        public Task AddAsync(
            Requisition requisition,
            CancellationToken cancellationToken = default) =>
            inner.AddAsync(requisition, cancellationToken);

        public Task<Requisition?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            inner.GetByIdAsync(id, cancellationToken);

        public Task<Requisition?> GetByIdInDepartmentAsync(
            Guid id,
            Guid departmentId,
            CancellationToken cancellationToken = default) =>
            inner.GetByIdInDepartmentAsync(id, departmentId, cancellationToken);

        public Task<Requisition?> GetByIdInDepartmentForUpdateAsync(
            Guid id,
            Guid departmentId,
            CancellationToken cancellationToken = default) =>
            inner.GetByIdInDepartmentForUpdateAsync(
                id,
                departmentId,
                cancellationToken);

        public Task<IReadOnlyCollection<Requisition>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            inner.GetAllAsync(cancellationToken);

        public Task<IReadOnlyCollection<Requisition>> GetAllInDepartmentAsync(
            Guid departmentId,
            CancellationToken cancellationToken = default) =>
            inner.GetAllInDepartmentAsync(departmentId, cancellationToken);

        public Task<bool> IsInventoryItemOnOpenRequisitionAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default) =>
            inner.IsInventoryItemOnOpenRequisitionAsync(
                inventoryItemId,
                cancellationToken);

        public Task<bool> IsInventoryItemReferencedAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default) =>
            inner.IsInventoryItemReferencedAsync(
                inventoryItemId,
                cancellationToken);

        public Task<int> GetNextMonthlySequenceAsync(
            int year,
            int month,
            CancellationToken cancellationToken = default) =>
            inner.GetNextMonthlySequenceAsync(year, month, cancellationToken);

        public Task<IReadOnlyCollection<RequisitionPpmpUsage>> GetPpmpItemUsageAsync(
            IReadOnlyCollection<Guid> ppmpItemIds,
            CancellationToken cancellationToken = default) =>
            inner.GetPpmpItemUsageAsync(ppmpItemIds, cancellationToken);

        public Task<T> ExecuteWithPpmpAllocationLocksAsync<T>(
            IReadOnlyCollection<Guid> ppmpItemIds,
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default) =>
            operation(cancellationToken);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            inner.SaveChangesAsync(cancellationToken);

        public Task AddItemAsync(
            RequisitionItem item,
            CancellationToken cancellationToken = default) =>
            inner.AddItemAsync(item, cancellationToken);
    }
}
