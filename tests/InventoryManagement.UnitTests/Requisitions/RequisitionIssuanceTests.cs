using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Delivery.Domain.Enums;
using Delivery.Infrastructure.Persistence;
using Delivery.Infrastructure.Persistence.Repositories;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Application.Services;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;
using Requisitions.Infrastructure.Persistence.Repositories;
using DeliveryEntity = Delivery.Domain.Entities.Delivery;
using DeliveryItemEntity = Delivery.Domain.Entities.DeliveryItem;

namespace InventoryManagement.UnitTests.Requisitions;

public class RequisitionIssuanceTests
{
    [Fact]
    public async Task CreateAsync_ApprovedRequisition_IssuesStockAndRecordsDocument()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync();

        // Act
        var issuance = await app.Service.CreateAsync(
            app.Requisition.Id,
            app.CreateRequest(),
            app.IssuerId);

        // Assert
        Assert.Matches(@"^ISS-\d{6}-\d{4}$", issuance.IssuanceNumber);
        Assert.Equal("Issued", issuance.Status);
        Assert.Equal(
            app.Requisition.RequisitionNumber,
            issuance.RequisitionNumber);
        Assert.Equal(app.IssuerId, issuance.IssuedBy?.EmployeeId);

        var item = Assert.Single(issuance.Items);
        Assert.Equal(app.Item.StockNumber, item.StockNumber);
        Assert.Equal(app.Item.Name, item.ItemName);
        Assert.Equal("Pieces", item.UnitOfMeasure);
        Assert.Equal(app.LocationA.Code, item.StorageLocationCode);
        Assert.Equal(5m, item.QuantityIssued);

        var document = await app.RequisitionsDb.RequisitionIssuances
            .Include(x => x.Items)
            .AsNoTracking()
            .SingleAsync();

        Assert.Equal(issuance.Id, document.Id);
        Assert.Single(document.Items);

        var requisition = await app.GetRequisitionAsync();
        Assert.Equal(RequisitionStatus.Fulfilled, requisition!.Status);
        Assert.Equal(
            requisition.Items.Single().QuantityRequested,
            requisition.Items.Single().FulfilledQuantity);

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(5m, locationBalance!.QuantityOnHand);
        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);

        var stockOut = Assert.Single(
            await app.InventoryService.GetStockTransactionsAsync(app.Item.Id),
            transaction =>
                transaction.TransactionType ==
                InventoryStockTransactionType.StockOut);

        Assert.Equal(issuance.IssuanceNumber, stockOut.ReferenceNumber);
        Assert.Contains(
            app.Requisition.RequisitionNumber,
            stockOut.Remarks);
        Assert.Equal(app.LocationA.Id, stockOut.StorageLocationId);
    }

    [Fact]
    public async Task CreateAsync_UnapprovedRequisition_IsRejected()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync(
            status: RequisitionStatus.Submitted);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateAsync(
                app.Requisition.Id,
                app.CreateRequest(),
                app.IssuerId));

        Assert.Contains("Only approved requisitions", exception.Message);

        await app.AssertNothingWasIssuedAsync();
    }

    [Fact]
    public async Task CreateAsync_InsufficientStock_IsRejected()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync(
            requestedQuantity: 20m,
            stockQuantity: 10m);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateAsync(
                app.Requisition.Id,
                app.CreateRequest(),
                app.IssuerId));

        Assert.Contains("Insufficient stock", exception.Message);

        await app.AssertNothingWasIssuedAsync();
    }

    [Fact]
    public async Task CreateAsync_InconsistentAggregateAndLocationBalances_IsRejected()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync();

        var aggregateBalance = await app.GetAggregateBalanceAsync();
        aggregateBalance!.DecreaseStock(2m);
        await app.InventoryDb.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateAsync(
                app.Requisition.Id,
                app.CreateRequest(),
                app.IssuerId));

        Assert.Contains("inconsistent stock balances", exception.Message);
        Assert.Contains(app.Item.StockNumber, exception.Message);

        Assert.Equal(
            0,
            await app.RequisitionsDb.RequisitionIssuances.CountAsync());

        var requisition = await app.GetRequisitionAsync();
        Assert.Equal(0m, requisition!.Items.Single().FulfilledQuantity);

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        Assert.Equal(10m, locationBalance!.QuantityOnHand);

        var stockOutCount = (await app.InventoryService
                .GetStockTransactionsAsync(app.Item.Id))
            .Count(transaction =>
                transaction.TransactionType ==
                InventoryStockTransactionType.StockOut);

        Assert.Equal(0, stockOutCount);
        Assert.Equal(8m, aggregateBalance.QuantityOnHand);
    }

    [Fact]
    public async Task CreateAsync_InactiveStorageLocation_IsRejected()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync();

        await app.InventoryService.SetStorageLocationActiveStatusAsync(
            app.LocationA.Id,
            false);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateAsync(
                app.Requisition.Id,
                app.CreateRequest(),
                app.IssuerId));

        Assert.Contains("inactive", exception.Message);

        await app.AssertNothingWasIssuedAsync();
    }

    [Fact]
    public async Task CreateAsync_QuantityAboveRemaining_IsRejected()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateAsync(
                app.Requisition.Id,
                app.CreateRequest(quantity: 6m),
                app.IssuerId));

        Assert.Contains("must be issued in full", exception.Message);

        await app.AssertNothingWasIssuedAsync();
    }

    [Fact]
    public async Task CreateAsync_PartialQuantity_IsRejectedForPhaseFour()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateAsync(
                app.Requisition.Id,
                app.CreateRequest(quantity: 3m),
                app.IssuerId));

        Assert.Contains("must be issued in full", exception.Message);

        await app.AssertNothingWasIssuedAsync();
    }

    [Fact]
    public async Task CreateAsync_Replay_DoesNotDeductStockTwice()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync();
        var request = app.CreateRequest();

        var first = await app.Service.CreateAsync(
            app.Requisition.Id,
            request,
            app.IssuerId);

        // Act
        var second = await app.Service.CreateAsync(
            app.Requisition.Id,
            request,
            app.IssuerId);

        // Assert
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(first.IssuanceNumber, second.IssuanceNumber);

        Assert.Equal(
            1,
            await app.RequisitionsDb.RequisitionIssuances.CountAsync());

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(5m, locationBalance!.QuantityOnHand);
        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);

        var stockOutCount = (await app.InventoryService
                .GetStockTransactionsAsync(app.Item.Id))
            .Count(transaction =>
                transaction.TransactionType ==
                InventoryStockTransactionType.StockOut);

        Assert.Equal(1, stockOutCount);
    }

    [Theory]
    [InlineData(RequisitionStatus.Cancelled)]
    [InlineData(RequisitionStatus.Fulfilled)]
    public async Task CreateAsync_CancelledOrFulfilledRequisition_IsRejected(
        RequisitionStatus status)
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync(
            status: status);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateAsync(
                app.Requisition.Id,
                app.CreateRequest(quantity: 1m),
                app.IssuerId));

        Assert.Contains(
            status == RequisitionStatus.Cancelled
                ? "cancelled"
                : "fulfilled",
            exception.Message);

        Assert.Equal(
            0,
            await app.RequisitionsDb.RequisitionIssuances.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_DispatchedDeliveryExists_IsRejectedWithoutDeductingStock()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync(
            deliveryStatus: DeliveryStatus.Dispatched);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateAsync(
                app.Requisition.Id,
                app.CreateRequest(),
                app.IssuerId));

        Assert.Contains("dispatched delivery", exception.Message);
        Assert.Contains("deduct stock twice", exception.Message);

        await app.AssertNothingWasIssuedAsync();

        var requisition = await app.GetRequisitionAsync();

        Assert.NotNull(requisition);
        Assert.Equal(RequisitionStatus.Approved, requisition.Status);
    }

    [Fact]
    public async Task CreateAsync_UndispatchedDelivery_StillAllowsIssuance()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync(
            deliveryStatus: DeliveryStatus.ReadyForDispatch);

        // Act
        var issuance = await app.Service.CreateAsync(
            app.Requisition.Id,
            app.CreateRequest(),
            app.IssuerId);

        // Assert
        Assert.Equal("Issued", issuance.Status);

        Assert.Equal(
            1,
            await app.RequisitionsDb.RequisitionIssuances.CountAsync());

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(5m, locationBalance!.QuantityOnHand);
        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);

        var requisition = await app.GetRequisitionAsync();

        Assert.NotNull(requisition);
        Assert.Equal(RequisitionStatus.Fulfilled, requisition.Status);
    }

    [Fact]
    public async Task CreateAsync_LegacyDirectFulfillmentAlreadyIssued_IsRejected()
    {
        // Arrange
        await using var app = await RequisitionIssuanceTestApp.CreateAsync();

        await app.InventoryService.IssueStockAtLocationAsync(
            new IssueStockAtLocationRequest(
                app.Item.Id,
                app.LocationA.Id,
                1m,
                app.Requisition.RequisitionNumber));

        var balanceAfterLegacyIssue =
            await app.GetAggregateBalanceAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateAsync(
                app.Requisition.Id,
                app.CreateRequest(),
                app.IssuerId));

        Assert.Contains(
            "direct requisition fulfillment",
            exception.Message);

        Assert.Equal(
            0,
            await app.RequisitionsDb.RequisitionIssuances.CountAsync());

        var balanceAfterRejection = await app.GetAggregateBalanceAsync();

        Assert.Equal(
            balanceAfterLegacyIssue!.QuantityOnHand,
            balanceAfterRejection!.QuantityOnHand);
    }

    [Fact]
    public async Task DeliveryDispatch_RejectsWhenRequisitionWasAlreadyIssued()
    {
        // Arrange
        var deliveryService = new FakeDeliveryService();
        var issuanceLookup = new IssuedDocumentLookupFake
        {
            HasIssuedDocument = true
        };

        var workflow = new DeliveryDispatchService(
            deliveryService,
            new ThrowingRequisitionService(),
            issuanceLookup);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => workflow.DispatchAsync(
                deliveryService.Delivery.Id,
                Guid.NewGuid()));

        Assert.Contains("deduct stock twice", exception.Message);
        Assert.False(deliveryService.DispatchCalled);
    }

    private sealed class RequisitionIssuanceTestApp : IAsyncDisposable
    {
        private RequisitionIssuanceTestApp(
            RequisitionsDbContext requisitionsDb,
            InventoryDbContext inventoryDb,
            DeliveryDbContext deliveryDb,
            InventoryService inventoryService,
            RequisitionIssuanceService service,
            Requisition requisition,
            RequisitionItem requisitionItem,
            InventoryItem item,
            StorageLocation locationA,
            StorageLocation locationB,
            Guid issuerId)
        {
            RequisitionsDb = requisitionsDb;
            InventoryDb = inventoryDb;
            DeliveryDb = deliveryDb;
            InventoryService = inventoryService;
            Service = service;
            Requisition = requisition;
            RequisitionItem = requisitionItem;
            Item = item;
            LocationA = locationA;
            LocationB = locationB;
            IssuerId = issuerId;
        }

        public RequisitionsDbContext RequisitionsDb { get; }

        public InventoryDbContext InventoryDb { get; }

        public DeliveryDbContext DeliveryDb { get; }

        public InventoryService InventoryService { get; }

        public RequisitionIssuanceService Service { get; }

        public Requisition Requisition { get; }

        public RequisitionItem RequisitionItem { get; }

        public InventoryItem Item { get; }

        public StorageLocation LocationA { get; }

        public StorageLocation LocationB { get; }

        public Guid IssuerId { get; }

        public static async Task<RequisitionIssuanceTestApp> CreateAsync(
            RequisitionStatus status = RequisitionStatus.Approved,
            decimal requestedQuantity = 5m,
            decimal stockQuantity = 10m,
            DeliveryStatus? deliveryStatus = null)
        {
            var requisitionsDb = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseInMemoryDatabase(
                        $"requisitions-issuance-{Guid.NewGuid():N}")
                    .Options);

            var inventoryDb = new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseInMemoryDatabase(
                        $"inventory-issuance-{Guid.NewGuid():N}")
                    .Options);

            var deliveryDb = new DeliveryDbContext(
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseInMemoryDatabase(
                        $"delivery-issuance-{Guid.NewGuid():N}")
                    .Options);

            var inventoryService = new InventoryService(
                new InventoryRepository(inventoryDb),
                new FakeItemUsageLookup());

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

            var locationA = await inventoryService.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id,
                    "A-01",
                    "Aisle 1"));

            var locationB = await inventoryService.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id,
                    "A-02",
                    "Aisle 2"));

            if (stockQuantity > 0)
            {
                await inventoryService.ReceiveStockAtLocationAsync(
                    new ReceiveStockAtLocationRequest(
                        item.Id,
                        locationA.Id,
                        stockQuantity,
                        "OPENING-STOCK"));
            }

            var organization = new FakeRequisitionOrganizationDirectory();
            var departmentId = organization.AddDepartment(
                "RC-001",
                "Administration");
            var requesterId = organization.AddEmployee(
                departmentId,
                "EMP-001",
                "Maria",
                "Santos");
            var receiverId = organization.AddEmployee(
                departmentId,
                "EMP-002",
                "Juan",
                "Dela Cruz");
            var issuerId = organization.AddEmployee(
                departmentId,
                "EMP-003",
                "Ana",
                "Reyes");
            var approverId = organization.AddEmployee(
                departmentId,
                "EMP-004",
                "Pedro",
                "Cruz");

            var requisition = new Requisition(
                requesterId,
                departmentId,
                Guid.NewGuid(),
                "Office supplies",
                receiverId);

            requisition.AssignRequisitionNumber("CS-26-12-001");

            var requisitionItem = new RequisitionItem(
                requisition.Id,
                Guid.NewGuid(),
                item.Id,
                requestedQuantity,
                10m);

            requisition.AddItem(requisitionItem);

            ApplyStatus(requisition, status);

            requisitionsDb.Requisitions.Add(requisition);
            await requisitionsDb.SaveChangesAsync();

            if (deliveryStatus is not null)
            {
                var delivery = new DeliveryEntity(
                    "DEL-26-12-001",
                    requisition.Id,
                    issuerId);

                delivery.AddItem(new DeliveryItemEntity(
                    item.Id,
                    locationA.Id,
                    requestedQuantity));

                ApplyDeliveryStatus(delivery, deliveryStatus.Value);

                deliveryDb.Deliveries.Add(delivery);
                await deliveryDb.SaveChangesAsync();
            }

            var approvals = new FakeRequisitionApprovalSummaryProvider();
            approvals.Summaries[requisition.Id] =
                new RequisitionApprovalSummary(
                    requisition.Id,
                    true,
                    false,
                    null,
                    approverId,
                    DateTime.UtcNow);

            var service = new RequisitionIssuanceService(
                new RequisitionRepository(requisitionsDb),
                new RequisitionIssuanceRepository(requisitionsDb),
                new RequisitionIssuanceInventoryService(
                    inventoryService,
                    new DeliveryRepository(deliveryDb)),
                new FakeRequisitionIssuanceUnitOfWork(),
                organization,
                approvals);

            return new RequisitionIssuanceTestApp(
                requisitionsDb,
                inventoryDb,
                deliveryDb,
                inventoryService,
                service,
                requisition,
                requisitionItem,
                item,
                locationA,
                locationB,
                issuerId);
        }

        public CreateRequisitionIssuanceRequest CreateRequest(
            decimal? quantity = null,
            Guid? storageLocationId = null)
        {
            return new CreateRequisitionIssuanceRequest
            {
                Remarks = "Issued by the warehouse.",
                Items =
                [
                    new CreateRequisitionIssuanceItemRequest
                    {
                        RequisitionItemId = RequisitionItem.Id,
                        StorageLocationId =
                            storageLocationId ?? LocationA.Id,
                        QuantityIssued = quantity ??
                            RequisitionItem.QuantityRequested -
                            RequisitionItem.FulfilledQuantity
                    }
                ]
            };
        }

        public Task<InventoryStockBalance?> GetAggregateBalanceAsync()
        {
            return InventoryService.GetStockBalanceAsync(Item.Id);
        }

        public Task<InventoryLocationStockBalance?> GetLocationBalanceAsync(
            Guid storageLocationId)
        {
            return InventoryService.GetLocationStockBalanceAsync(
                Item.Id,
                storageLocationId);
        }

        public Task<Requisition?> GetRequisitionAsync()
        {
            return RequisitionsDb.Requisitions
                .Include(x => x.Items)
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == Requisition.Id);
        }

        public async Task AssertNothingWasIssuedAsync()
        {
            Assert.Equal(
                0,
                await RequisitionsDb.RequisitionIssuances.CountAsync());

            var requisition = await GetRequisitionAsync();

            Assert.NotNull(requisition);
            Assert.Equal(
                0m,
                requisition.Items.Single().FulfilledQuantity);

            var locationBalance = await GetLocationBalanceAsync(
                LocationA.Id);
            var aggregateBalance = await GetAggregateBalanceAsync();

            Assert.Equal(10m, locationBalance!.QuantityOnHand);
            Assert.Equal(10m, aggregateBalance!.QuantityOnHand);

            var stockOutCount = (await InventoryService
                    .GetStockTransactionsAsync(Item.Id))
                .Count(transaction =>
                    transaction.TransactionType ==
                    InventoryStockTransactionType.StockOut);

            Assert.Equal(0, stockOutCount);
        }

        public async ValueTask DisposeAsync()
        {
            await RequisitionsDb.DisposeAsync();
            await InventoryDb.DisposeAsync();
            await DeliveryDb.DisposeAsync();
        }

        private static void ApplyDeliveryStatus(
            DeliveryEntity delivery,
            DeliveryStatus status)
        {
            switch (status)
            {
                case DeliveryStatus.Preparing:
                    return;

                case DeliveryStatus.ReadyForDispatch:
                    delivery.MarkReadyForDispatch();
                    return;

                case DeliveryStatus.Dispatched:
                    delivery.MarkReadyForDispatch();
                    delivery.Dispatch(Guid.NewGuid());
                    return;

                case DeliveryStatus.Cancelled:
                    delivery.Cancel();
                    return;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(status),
                        status,
                        "Unsupported delivery status for the test.");
            }
        }

        private static void ApplyStatus(
            Requisition requisition,
            RequisitionStatus status)
        {
            switch (status)
            {
                case RequisitionStatus.Draft:
                    return;

                case RequisitionStatus.Submitted:
                    requisition.Submit();
                    return;

                case RequisitionStatus.Approved:
                    requisition.Submit();
                    requisition.Approve();
                    return;

                case RequisitionStatus.Rejected:
                    requisition.Submit();
                    requisition.Reject();
                    return;

                case RequisitionStatus.Cancelled:
                    requisition.Submit();
                    requisition.Cancel();
                    return;

                case RequisitionStatus.Fulfilled:
                    requisition.Submit();
                    requisition.Approve();
                    requisition.BeginFulfillment();
                    requisition.MarkFulfilled();
                    return;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(status),
                        status,
                        "Unsupported requisition status for the test.");
            }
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
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<bool> IsItemReferencedByHistoryAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }
    }

    private sealed class FakeDeliveryService : IDeliveryService
    {
        public DeliveryResponse Delivery { get; } = new()
        {
            Id = Guid.NewGuid(),
            DeliveryNumber = "DEL-TEST",
            RequisitionId = Guid.NewGuid(),
            Status = global::Delivery.Domain.Enums.DeliveryStatus.ReadyForDispatch
        };

        public bool DispatchCalled { get; private set; }

        public Task<DeliveryResponse> CreateAsync(
            CreateDeliveryRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DeliveryResponse?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<DeliveryResponse?>(Delivery);

        public Task<IReadOnlyList<DeliveryResponse>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DeliveryResponse> MarkReadyForDispatchAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DeliveryResponse> DispatchAsync(
            Guid id,
            Guid dispatchedByEmployeeId,
            CancellationToken cancellationToken = default)
        {
            DispatchCalled = true;
            return Task.FromResult(Delivery);
        }

        public Task CancelAsync(
            Guid id,
            string? remarks = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class IssuedDocumentLookupFake
        : IRequisitionIssuanceService
    {
        public bool HasIssuedDocument { get; set; }

        public Task<RequisitionIssuanceDetailResponse> CreateAsync(
            Guid requisitionId,
            CreateRequisitionIssuanceRequest request,
            Guid issuedByEmployeeId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<RequisitionIssuanceResponse>>
            GetByRequisitionIdAsync(
                Guid requisitionId,
                CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionIssuanceDetailResponse?> GetByIdAsync(
            Guid issuanceId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> HasIssuedDocumentAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(HasIssuedDocument);
    }

    private sealed class ThrowingRequisitionService : IRequisitionService
    {
        public Task<RequisitionResponse> CreateAsync(
            CreateRequisitionRequest request,
            Guid requestedByEmployeeId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> ChangeReceivedByAsync(
            Guid requisitionId,
            UpdateRequisitionReceivedByRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<RequisitionResponse>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> AddItemAsync(
            Guid requisitionId,
            AddRequisitionItemRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> UpdateItemAsync(
            Guid requisitionId,
            Guid requisitionItemId,
            UpdateRequisitionItemRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> RemoveItemAsync(
            Guid requisitionId,
            Guid requisitionItemId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> SubmitAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> ApproveAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> RejectAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> CancelAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> FulfillAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> MarkFulfilledAfterDeliveryAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
