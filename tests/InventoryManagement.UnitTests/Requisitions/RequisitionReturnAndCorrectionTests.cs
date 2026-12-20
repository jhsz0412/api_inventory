using BuildingBlocks.Application.Security;
using Delivery.Infrastructure.Persistence;
using Delivery.Infrastructure.Persistence.Repositories;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using InventoryManagement.UnitTests.Inventory;
using InventoryManagement.UnitTests.Notifications;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Services;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;
using Requisitions.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Requisitions;

/// <summary>
/// Focused tests for warehouse returns and issuance corrections,
/// including the direction of the compensating stock movements.
/// </summary>
public class RequisitionReturnAndCorrectionTests
{
    [Fact]
    public async Task Return_IssuedQuantity_ReceivesStockAndCreatesStockIn()
    {
        await using var app = await ReturnCorrectionTestApp.CreateAsync();

        var response = await app.ReturnService.CreateAsync(
            app.Issuance.Id,
            app.CreateReturnRequest(2m));

        Assert.Matches(@"^RTR-\d{6}-\d{4}$", response.ReferenceNumber);
        var line = Assert.Single(response.Items);
        Assert.Equal(2m, line.QuantityReturned);

        var balance = await app.GetLocationBalanceAsync(app.Location.Id);
        Assert.Equal(7m, balance);

        var transactions = await app.InventoryService.GetStockTransactionsAsync(
            app.Item.Id);

        var stockIn = Assert.Single(
            transactions,
            transaction =>
                transaction.TransactionType ==
                    InventoryStockTransactionType.StockIn &&
                transaction.ReferenceNumber ==
                    $"{response.ReferenceNumber}-1");
        Assert.Equal(app.Location.Id, stockIn.StorageLocationId);

        // The original issuance transaction must stay untouched.
        Assert.Contains(
            transactions,
            transaction =>
                transaction.TransactionType ==
                InventoryStockTransactionType.StockOut &&
                transaction.ReferenceNumber == app.Issuance.IssuanceNumber);
    }

    [Fact]
    public async Task Return_MoreThanIssued_IsRejected()
    {
        await using var app = await ReturnCorrectionTestApp.CreateAsync();

        await app.ReturnService.CreateAsync(
            app.Issuance.Id,
            app.CreateReturnRequest(3m));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.ReturnService.CreateAsync(
                app.Issuance.Id,
                app.CreateReturnRequest(3m)));

        Assert.Contains("would exceed", exception.Message);

        var balance = await app.GetLocationBalanceAsync(app.Location.Id);
        Assert.Equal(8m, balance);
    }

    [Fact]
    public async Task Return_SameRequestTwice_ReplaysWithoutReceivingStockAgain()
    {
        await using var app = await ReturnCorrectionTestApp.CreateAsync();

        var request = app.CreateReturnRequest(2m);

        var first = await app.ReturnService.CreateAsync(
            app.Issuance.Id,
            request);

        var second = await app.ReturnService.CreateAsync(
            app.Issuance.Id,
            request);

        Assert.Equal(first.Id, second.Id);

        var balance = await app.GetLocationBalanceAsync(app.Location.Id);
        Assert.Equal(7m, balance);
    }

    [Fact]
    public async Task Return_UnknownStorageLocation_IsRejected()
    {
        await using var app = await ReturnCorrectionTestApp.CreateAsync();

        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.ReturnService.CreateAsync(
                app.Issuance.Id,
                app.CreateReturnRequest(
                    1m,
                    storageLocationId: Guid.NewGuid())));

        Assert.Contains("was not found", exception.Message);

        var balance = await app.GetLocationBalanceAsync(app.Location.Id);
        Assert.Equal(5m, balance);
    }

    [Fact]
    public async Task Correction_LowerQuantity_ReceivesTheDifference()
    {
        await using var app = await ReturnCorrectionTestApp.CreateAsync();

        var response = await app.CorrectionService.CreateAsync(
            app.Issuance.Id,
            app.CreateCorrectionRequest(3m),
            app.EmployeeId);

        Assert.Matches(@"^COR-\d{6}-\d{4}$", response.ReferenceNumber);

        var line = Assert.Single(response.Items);
        Assert.Equal(5m, line.OriginalQuantity);
        Assert.Equal(3m, line.CorrectedQuantity);
        Assert.Equal(-2m, line.Difference);

        // 5 issued, corrected to 3: 2 units come back into stock.
        var balance = await app.GetLocationBalanceAsync(app.Location.Id);
        Assert.Equal(7m, balance);

        var stockIn = Assert.Single(
            await app.InventoryService.GetStockTransactionsAsync(app.Item.Id),
            transaction =>
                transaction.TransactionType ==
                    InventoryStockTransactionType.StockIn &&
                transaction.ReferenceNumber ==
                    $"{response.ReferenceNumber}-1");

        Assert.Equal(2m, stockIn.Quantity);
    }

    [Fact]
    public async Task Correction_HigherQuantity_IssuesTheDifference()
    {
        await using var app = await ReturnCorrectionTestApp.CreateAsync();

        var response = await app.CorrectionService.CreateAsync(
            app.Issuance.Id,
            app.CreateCorrectionRequest(7m),
            app.EmployeeId);

        // 5 issued, corrected to 7: 2 more units leave stock.
        var balance = await app.GetLocationBalanceAsync(app.Location.Id);
        Assert.Equal(3m, balance);

        var stockOuts = (await app.InventoryService
                .GetStockTransactionsAsync(app.Item.Id))
            .Where(transaction =>
                transaction.TransactionType ==
                InventoryStockTransactionType.StockOut)
            .ToArray();

        var correctionOut = Assert.Single(
            stockOuts,
            transaction =>
                transaction.ReferenceNumber ==
                $"{response.ReferenceNumber}-1");

        Assert.Equal(2m, correctionOut.Quantity);
    }

    [Fact]
    public async Task Correction_SameQuantity_IsRejected()
    {
        await using var app = await ReturnCorrectionTestApp.CreateAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.CorrectionService.CreateAsync(
                app.Issuance.Id,
                app.CreateCorrectionRequest(5m),
                app.EmployeeId));
    }

    [Fact]
    public async Task Correction_Twice_IsRejected()
    {
        await using var app = await ReturnCorrectionTestApp.CreateAsync();

        await app.CorrectionService.CreateAsync(
            app.Issuance.Id,
            app.CreateCorrectionRequest(4m),
            app.EmployeeId);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.CorrectionService.CreateAsync(
                app.Issuance.Id,
                app.CreateCorrectionRequest(3m),
                app.EmployeeId));

        Assert.Contains("already been corrected", exception.Message);
    }

    [Fact]
    public async Task Correction_BelowReturnedQuantity_IsRejected()
    {
        await using var app = await ReturnCorrectionTestApp.CreateAsync();

        await app.ReturnService.CreateAsync(
            app.Issuance.Id,
            app.CreateReturnRequest(4m));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.CorrectionService.CreateAsync(
                app.Issuance.Id,
                app.CreateCorrectionRequest(2m),
                app.EmployeeId));

        Assert.Contains("cannot be lower than", exception.Message);
    }

    [Fact]
    public async Task Return_AfterLowerCorrection_UsesCorrectedQuantity()
    {
        await using var app = await ReturnCorrectionTestApp.CreateAsync();

        await app.CorrectionService.CreateAsync(
            app.Issuance.Id,
            app.CreateCorrectionRequest(3m),
            app.EmployeeId);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.ReturnService.CreateAsync(
                app.Issuance.Id,
                app.CreateReturnRequest(4m)));

        Assert.Contains("would exceed", exception.Message);
    }

    [Fact]
    public async Task Return_RaisesIssuanceReturnedNotificationOnce()
    {
        var sink = new RecordingRequisitionNotificationSink();
        await using var app = await ReturnCorrectionTestApp.CreateAsync(sink);
        var request = app.CreateReturnRequest(2m);

        var response = await app.ReturnService.CreateAsync(
            app.Issuance.Id,
            request);
        await app.ReturnService.CreateAsync(app.Issuance.Id, request);

        var notification = Assert.Single(sink.Notifications);
        Assert.Equal(
            RequisitionFulfillmentNotificationKind.IssuanceReturned,
            notification.Kind);
        Assert.Equal(app.Issuance.RequisitionId, notification.RequisitionId);
        Assert.Equal(response.Id, notification.DocumentId);
        Assert.Equal(response.ReferenceNumber, notification.DocumentNumber);
        Assert.Equal(app.EmployeeId, notification.ActorEmployeeId);
        Assert.Equal(
            app.Issuance.IssuedByEmployeeId,
            notification.IssuedByEmployeeId);
        Assert.Equal(
            app.Issuance.IssuanceNumber,
            notification.SourceDocumentNumber);
    }

    [Fact]
    public async Task Correction_RaisesIssuanceCorrectedNotificationOnce()
    {
        var sink = new RecordingRequisitionNotificationSink();
        await using var app = await ReturnCorrectionTestApp.CreateAsync(sink);
        var request = app.CreateCorrectionRequest(3m);

        var response = await app.CorrectionService.CreateAsync(
            app.Issuance.Id,
            request,
            app.EmployeeId);
        await app.CorrectionService.CreateAsync(
            app.Issuance.Id,
            request,
            app.EmployeeId);

        var notification = Assert.Single(sink.Notifications);
        Assert.Equal(
            RequisitionFulfillmentNotificationKind.IssuanceCorrected,
            notification.Kind);
        Assert.Equal(app.Issuance.RequisitionId, notification.RequisitionId);
        Assert.Equal(response.Id, notification.DocumentId);
        Assert.Equal(response.ReferenceNumber, notification.DocumentNumber);
        Assert.Equal(app.EmployeeId, notification.ActorEmployeeId);
        Assert.Equal(
            app.Issuance.IssuedByEmployeeId,
            notification.IssuedByEmployeeId);
        Assert.Equal(
            app.Issuance.IssuanceNumber,
            notification.SourceDocumentNumber);
    }

    [Fact]
    public async Task RejectedCorrection_DoesNotRaiseNotification()
    {
        var sink = new RecordingRequisitionNotificationSink();
        await using var app = await ReturnCorrectionTestApp.CreateAsync(sink);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.CorrectionService.CreateAsync(
                app.Issuance.Id,
                app.CreateCorrectionRequest(5m),
                app.EmployeeId));

        Assert.Empty(sink.Notifications);
    }

    private sealed class ReturnProcessingDepartment(Guid departmentId) : IProcessingDepartmentDirectory
    {
        public Task<Guid?> GetProcessingDepartmentIdAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<Guid?>(departmentId);
    }

    private sealed class StandaloneReturnScope : IDeliveryReturnScope
    {
        public Task<bool> HasDeliveryAsync(Guid issuanceId, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class ReturnCorrectionTestApp : IAsyncDisposable
    {
        private readonly RequisitionsDbContext _requisitionsDb;
        private readonly InventoryDbContext _inventoryDb;
        private readonly DeliveryDbContext _deliveryDb;

        private ReturnCorrectionTestApp(
            RequisitionsDbContext requisitionsDb,
            InventoryDbContext inventoryDb,
            DeliveryDbContext deliveryDb,
            InventoryService inventoryService,
            RequisitionIssuanceReturnService returnService,
            RequisitionIssuanceCorrectionService correctionService,
            RequisitionIssuance issuance,
            InventoryItem item,
            StorageLocation location,
            Guid employeeId,
            RecordingRequisitionNotificationSink notificationSink)
        {
            _requisitionsDb = requisitionsDb;
            _inventoryDb = inventoryDb;
            _deliveryDb = deliveryDb;
            InventoryService = inventoryService;
            ReturnService = returnService;
            CorrectionService = correctionService;
            Issuance = issuance;
            Item = item;
            Location = location;
            EmployeeId = employeeId;
            NotificationSink = notificationSink;
        }

        public InventoryService InventoryService { get; }

        public RequisitionIssuanceReturnService ReturnService { get; }

        public RequisitionIssuanceCorrectionService CorrectionService { get; }

        public RequisitionIssuance Issuance { get; }

        public InventoryItem Item { get; }

        public StorageLocation Location { get; }

        public Guid EmployeeId { get; }

        public RecordingRequisitionNotificationSink NotificationSink { get; }

        public static async Task<ReturnCorrectionTestApp> CreateAsync(
            RecordingRequisitionNotificationSink? notificationSink = null)
        {
            notificationSink ??= new RecordingRequisitionNotificationSink();
            var requisitionsDb = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseInMemoryDatabase(
                        $"requisitions-return-{Guid.NewGuid():N}")
                    .Options);

            var inventoryDb = new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseInMemoryDatabase(
                        $"inventory-return-{Guid.NewGuid():N}")
                    .Options);

            var deliveryDb = new DeliveryDbContext(
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseInMemoryDatabase(
                        $"delivery-return-{Guid.NewGuid():N}")
                    .Options);

            var inventoryService = new InventoryService(
                new InventoryRepository(inventoryDb),
                new FakeItemUsageLookup(),
                InventoryAccessTestData.Provider());

            var warehouse = await inventoryService.CreateWarehouseAsync(
                new CreateWarehouseRequest("WH-001", "Main Warehouse"));

            var category = new InventoryCategory("CAT-001", "Category");
            var unit = new UnitOfMeasure("PCS", "Pieces");

            inventoryDb.InventoryCategories.Add(category);
            inventoryDb.UnitsOfMeasure.Add(unit);
            await inventoryDb.SaveChangesAsync();

            var item = await inventoryService.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "ITEM-001",
                    "Ballpen",
                    category.Id,
                    unit.Id,
                    null,
                    0m));

            var location = await inventoryService.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id,
                    "A-01",
                    "Aisle 1"));

            await inventoryService.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    item.Id,
                    location.Id,
                    10m,
                    "OPENING-STOCK"));

            // Simulate a completed issuance of 5 units: the opening
            // balance is reduced by 5 and one StockOut transaction is
            // recorded exactly as the issuance service does it.
            await inventoryService.IssueStockAtLocationAsync(
                new IssueStockAtLocationRequest(
                    item.Id,
                    location.Id,
                    5m,
                    "ISS-202612-0001",
                    "Warehouse issuance ISS-202612-0001"));

            var employeeId = Guid.NewGuid();

            // Returns and corrections resolve visibility through the parent
            // requisition, so the test must seed a real requisition in the
            // caller's department.
            var departmentId = Guid.NewGuid();

            var requisition = new Requisition(
                Guid.NewGuid(),
                departmentId,
                Guid.NewGuid(),
                "Warehouse return test");

            requisition.AssignRequisitionNumber("CS-26-12-001");

            var requisitionItem = new RequisitionItem(
                requisition.Id,
                Guid.NewGuid(),
                item.Id,
                5m,
                10m);

            requisition.AddItem(requisitionItem);
            requisition.Submit();

            requisitionsDb.Requisitions.Add(requisition);

            var issuance = new RequisitionIssuance(
                "ISS-202612-0001",
                requisition.Id,
                employeeId,
                Guid.NewGuid(),
                "Issued by the warehouse.");

            issuance.AddItem(new RequisitionIssuanceItem(
                issuance.Id,
                requisitionItem.Id,
                item.Id,
                location.Id,
                5m));

            issuance.MarkIssued();

            requisitionsDb.RequisitionIssuances.Add(issuance);
            await requisitionsDb.SaveChangesAsync();

            var issuanceRepository =
                new RequisitionIssuanceRepository(requisitionsDb);

            var requisitionRepository =
                new RequisitionRepository(requisitionsDb);

            var accessContextProvider = new FakeAccessContextProvider(
                new AccessContext(
                    Guid.NewGuid(),
                    employeeId,
                    departmentId,
                    ["requisitions.returns.create", "requisitions.returns.read"]));

            var inventoryAdapter = new RequisitionIssuanceInventoryService(
                inventoryService,
                new DeliveryRepository(deliveryDb));

            var unitOfWork = new FakeRequisitionIssuanceUnitOfWork();

            var returnService = new RequisitionIssuanceReturnService(
                issuanceRepository,
                new RequisitionIssuanceReturnRepository(requisitionsDb),
                new RequisitionIssuanceCorrectionRepository(requisitionsDb),
                new RequisitionReturnNumberSequenceRepository(requisitionsDb),
                inventoryAdapter,
                unitOfWork,
                new ReturnProcessingDepartment(departmentId),
                new StandaloneReturnScope(),
                accessContextProvider,
                notificationSink);

            var correctionService =
                new RequisitionIssuanceCorrectionService(
                    issuanceRepository,
                    new RequisitionIssuanceCorrectionRepository(
                        requisitionsDb),
                    new RequisitionIssuanceReturnRepository(requisitionsDb),
                    new RequisitionCorrectionNumberSequenceRepository(
                        requisitionsDb),
                    inventoryAdapter,
                    unitOfWork,
                    requisitionRepository,
                    accessContextProvider,
                    notificationSink);

            return new ReturnCorrectionTestApp(
                requisitionsDb,
                inventoryDb,
                deliveryDb,
                inventoryService,
                returnService,
                correctionService,
                issuance,
                item,
                location,
                employeeId,
                notificationSink);
        }

        public CreateRequisitionIssuanceReturnRequest CreateReturnRequest(
            decimal quantity,
            Guid? storageLocationId = null)
        {
            return new CreateRequisitionIssuanceReturnRequest
            {
                RequestId = Guid.NewGuid(),
                Remarks = "Returned by the requestor.",
                Items =
                [
                    new CreateRequisitionIssuanceReturnItemRequest
                    {
                        IssuanceItemId =
                            Issuance.Items.Single().Id,
                        StorageLocationId =
                            storageLocationId ?? Location.Id,
                        QuantityReturned = quantity
                    }
                ]
            };
        }

        public CreateRequisitionIssuanceCorrectionRequest
            CreateCorrectionRequest(decimal correctedQuantity)
        {
            return new CreateRequisitionIssuanceCorrectionRequest
            {
                RequestId = Guid.NewGuid(),
                Remarks = "Corrected by the warehouse.",
                Items =
                [
                    new CreateRequisitionIssuanceCorrectionItemRequest
                    {
                        IssuanceItemId =
                            Issuance.Items.Single().Id,
                        CorrectedQuantity = correctedQuantity
                    }
                ]
            };
        }

        public async Task<decimal> GetLocationBalanceAsync(
            Guid storageLocationId)
        {
            var balance =
                await InventoryService.GetLocationStockBalanceAsync(
                    Item.Id,
                    storageLocationId);

            return balance?.QuantityOnHand ?? 0m;
        }

        public async ValueTask DisposeAsync()
        {
            await _requisitionsDb.DisposeAsync();
            await _inventoryDb.DisposeAsync();
            await _deliveryDb.DisposeAsync();
        }
    }

    private sealed class FakeRequisitionIssuanceUnitOfWork
        : IRequisitionIssuanceUnitOfWork
    {
        public Task<T> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default)
        {
            return operation(cancellationToken);
        }
    }

    private sealed class FakeItemUsageLookup : IInventoryItemUsageLookup
    {
        public Task<bool> IsItemOnOpenRequisitionAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<bool> IsItemReferencedByHistoryAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }
}
