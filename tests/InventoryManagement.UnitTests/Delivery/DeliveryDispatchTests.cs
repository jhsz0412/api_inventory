using Delivery.Application.Contracts;
using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Delivery.Application.Services;
using Delivery.Presentation.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using DeliveryEntity = Delivery.Domain.Entities.Delivery;
using DeliveryItemEntity = Delivery.Domain.Entities.DeliveryItem;
using DeliveryStatus = Delivery.Domain.Enums.DeliveryStatus;

namespace InventoryManagement.UnitTests.Delivery;

public class DeliveryDispatchTests
{
    private static readonly Guid DefaultProcessingDepartmentId =
        Guid.Parse("00000000-0000-0000-0000-0000000000A1");

    [Fact]
    public async Task DispatchAsync_ReadyDeliveryWithStock_DeductsStockAndMarksDispatched()
    {
        // Arrange
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 3m,
            stockQuantity: 5m);

        // Act
        var response = await app.Service.DispatchAsync(
            app.Delivery.Id,
            app.DispatchedByEmployeeId);

        // Assert
        Assert.Equal(DeliveryStatus.Dispatched, response.Status);
        Assert.Equal(
            app.DispatchedByEmployeeId,
            response.DispatchedByEmployeeId);

        var locationBalance = await app.GetLocationBalanceAsync();
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(2m, locationBalance!.QuantityOnHand);
        Assert.Equal(2m, aggregateBalance!.QuantityOnHand);

        var stored = await app.GetDeliveryStatusAsync();

        Assert.Equal(DeliveryStatus.Dispatched, stored);
    }

    [Fact]
    public async Task DispatchAsync_InsufficientStock_DoesNotMarkDeliveryDispatched()
    {
        // Arrange
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 6m,
            stockQuantity: 5m);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DispatchAsync(
                app.Delivery.Id,
                app.DispatchedByEmployeeId));

        Assert.Contains("Insufficient stock", exception.Message);

        Assert.Equal(
            DeliveryStatus.ReadyForDispatch,
            await app.GetDeliveryStatusAsync());

        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);
    }

    [Fact]
    public async Task DispatchAsync_DeliveryNotReadyForDispatch_DoesNotDeductStock()
    {
        // Arrange
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 2m,
            stockQuantity: 5m,
            markReadyForDispatch: false);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DispatchAsync(
                app.Delivery.Id,
                app.DispatchedByEmployeeId));

        Assert.Contains("ready for dispatch", exception.Message);

        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);

        Assert.Equal(
            DeliveryStatus.Preparing,
            await app.GetDeliveryStatusAsync());
    }

    [Fact]
    public async Task DispatchAsync_CancelledDelivery_DoesNotDeductStock()
    {
        // Arrange
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 2m,
            stockQuantity: 5m,
            markReadyForDispatch: false);

        await app.Service.CancelAsync(app.Delivery.Id, "No longer needed");

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DispatchAsync(
                app.Delivery.Id,
                app.DispatchedByEmployeeId));

        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);

        Assert.Equal(
            DeliveryStatus.Cancelled,
            await app.GetDeliveryStatusAsync());
    }

    [Fact]
    public async Task DispatchAsync_RepeatedRequest_DoesNotDeductStockTwice()
    {
        // Arrange
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 2m,
            stockQuantity: 5m);

        await app.Service.DispatchAsync(
            app.Delivery.Id,
            app.DispatchedByEmployeeId);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DispatchAsync(
                app.Delivery.Id,
                app.DispatchedByEmployeeId));

        var locationBalance = await app.GetLocationBalanceAsync();
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(3m, locationBalance!.QuantityOnHand);
        Assert.Equal(3m, aggregateBalance!.QuantityOnHand);

        var stockOutTransactions = await app.GetStockOutTransactionsAsync();

        Assert.Single(stockOutTransactions);
        Assert.Equal(2m, stockOutTransactions[0].Quantity);
    }

    [Fact]
    public async Task MarkReadyForDispatchAsync_PreparingDelivery_MarksReady()
    {
        // Arrange
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 2m,
            stockQuantity: 5m,
            markReadyForDispatch: false);

        // Act
        var response = await app.Service.MarkReadyForDispatchAsync(
            app.Delivery.Id);

        // Assert
        Assert.Equal(DeliveryStatus.ReadyForDispatch, response.Status);
        Assert.NotNull(response.ReadyForDispatchAtUtc);

        // No stock moved just by preparing the delivery.
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);
    }

    [Fact]
    public async Task CancelAsync_DispatchedDelivery_IsRejected()
    {
        // Arrange
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 2m,
            stockQuantity: 5m);

        await app.Service.DispatchAsync(
            app.Delivery.Id,
            app.DispatchedByEmployeeId);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CancelAsync(app.Delivery.Id, "Too late"));

        Assert.Contains("dispatched delivery cannot be cancelled", exception.Message);

        Assert.Equal(
            DeliveryStatus.Dispatched,
            await app.GetDeliveryStatusAsync());
    }

    private sealed class DeliveryDispatchTestApp : IAsyncDisposable
    {
        private readonly Guid _inventoryItemId;

        private DeliveryDispatchTestApp(
            DeliveryDbContext deliveryDb,
            InventoryDbContext inventoryDb,
            DeliveryService service,
            DeliveryEntity delivery,
            Guid inventoryItemId,
            StorageLocation location,
            Guid dispatchedByEmployeeId)
        {
            DeliveryDb = deliveryDb;
            InventoryDb = inventoryDb;
            Service = service;
            Delivery = delivery;
            _inventoryItemId = inventoryItemId;
            Location = location;
            DispatchedByEmployeeId = dispatchedByEmployeeId;
        }

        public DeliveryDbContext DeliveryDb { get; }

        public InventoryDbContext InventoryDb { get; }

        public DeliveryService Service { get; }

        public DeliveryEntity Delivery { get; }

        public StorageLocation Location { get; }

        public Guid DispatchedByEmployeeId { get; }

        public Guid InventoryItemId => _inventoryItemId;

        public static async Task<DeliveryDispatchTestApp> CreateAsync(
            decimal quantityPrepared,
            decimal stockQuantity,
            bool markReadyForDispatch = true,
            AccessContext? accessContext = null,
            IRequisitionDeliveryLookup? requisitionLookup = null,
            FakeDeliveryIssuanceLookup? issuanceLookup = null,
            Guid? processingDepartmentId = null)
        {
            var deliveryOptions =
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseInMemoryDatabase($"delivery-dispatch-{Guid.NewGuid():N}")
                    .Options;

            var inventoryOptions =
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseInMemoryDatabase($"delivery-inventory-{Guid.NewGuid():N}")
                    .Options;

            var deliveryDb = new DeliveryDbContext(deliveryOptions);
            var inventoryDb = new InventoryDbContext(inventoryOptions);

            var inventoryRepository = new InventoryRepository(inventoryDb);
            var inventoryService = new InventoryService(
                inventoryRepository,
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
                    "Item",
                    category.Id,
                    unit.Id,
                    null,
                    0m));

            var location = await inventoryService.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id,
                    "LOC-A",
                    "Location A"));

            await inventoryService.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    item.Id,
                    location.Id,
                    stockQuantity,
                    "OPEN-A"));

            var delivery = new DeliveryEntity(
                $"DEL-{Guid.NewGuid():N}",
                Guid.NewGuid(),
                Guid.NewGuid());

            delivery.AddItem(new DeliveryItemEntity(
                item.Id,
                location.Id,
                quantityPrepared));

            if (markReadyForDispatch)
            {
                delivery.MarkReadyForDispatch();
            }

            var repository = new DeliveryRepository(deliveryDb);
            await repository.AddAsync(delivery);
            await repository.SaveChangesAsync();

            var effectiveProcessingDepartmentId =
                processingDepartmentId ?? DefaultProcessingDepartmentId;

            var service = new DeliveryService(
                repository,
                inventoryService,
                requisitionLookup ?? new ThrowingRequisitionLookup(),
                new DeliveryDispatchUnitOfWork(deliveryDb, inventoryDb),
                accessContext is null
                    ? new FakeAccessContextProvider(
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        effectiveProcessingDepartmentId,
                        [])
                    : new FixedAccessContextProvider(accessContext),
                issuanceLookup ?? new FakeDeliveryIssuanceLookup(),
                new FakeDeliveryProcessingDepartmentDirectory(
                    effectiveProcessingDepartmentId));

            return new DeliveryDispatchTestApp(
                deliveryDb,
                inventoryDb,
                service,
                delivery,
                item.Id,
                location,
                Guid.NewGuid());
        }

        public Task<InventoryLocationStockBalance?> GetLocationBalanceAsync()
        {
            return InventoryDb.InventoryLocationStockBalances
                .AsNoTracking()
                .SingleOrDefaultAsync(x =>
                    x.InventoryItemId == _inventoryItemId &&
                    x.StorageLocationId == Location.Id);
        }

        public Task<InventoryStockBalance?> GetAggregateBalanceAsync()
        {
            return InventoryDb.InventoryStockBalances
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.InventoryItemId == _inventoryItemId);
        }

        public async Task<DeliveryStatus> GetDeliveryStatusAsync()
        {
            return await DeliveryDb.Deliveries
                .AsNoTracking()
                .Where(x => x.Id == Delivery.Id)
                .Select(x => x.Status)
                .SingleAsync();
        }

        public async Task<IReadOnlyList<InventoryStockTransaction>>
            GetStockOutTransactionsAsync()
        {
            return await InventoryDb.InventoryStockTransactions
                .AsNoTracking()
                .Where(x =>
                    x.InventoryItemId == _inventoryItemId &&
                    x.TransactionType ==
                        InventoryStockTransactionType.StockOut)
                .ToListAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await DeliveryDb.DisposeAsync();
            await InventoryDb.DisposeAsync();
        }
    }

    [Fact]
    public async Task CreateAsync_FulfilledRequisitionWithIssuance_IsAllowed()
    {
        var departmentId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();
        var issuanceId = Guid.NewGuid();
        var requisitionLookup = new FixedRequisitionLookup(
            requisitionId,
            "Fulfilled",
            departmentId);
        var issuanceLookup = new FakeDeliveryIssuanceLookup();

        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 2m,
            stockQuantity: 5m,
            accessContext: CreateAccessContext(DefaultProcessingDepartmentId),
            requisitionLookup: requisitionLookup,
            issuanceLookup: issuanceLookup);

        requisitionLookup.ItemQuantityRequested = 2m;
        requisitionLookup.InventoryItemId = app.InventoryItemId;
        issuanceLookup.Issuances[issuanceId] = new DeliveryIssuanceSource(
            issuanceId,
            "ISS-202612-0001",
            requisitionId,
            "Issued",
            [new DeliveryIssuanceLineSource(
                app.InventoryItemId,
                app.Location.Id,
                2m)]);

        var response = await app.Service.CreateAsync(
            new CreateDeliveryRequest
            {
                RequisitionId = requisitionId,
                IssuanceId = issuanceId,
                PreparedByEmployeeId = Guid.NewGuid(),
                Items = [
                    new CreateDeliveryItemRequest
                    {
                        InventoryItemId = app.InventoryItemId,
                        StorageLocationId = app.Location.Id,
                        QuantityPrepared = 2m
                    }
                ]
            });

        Assert.Equal(issuanceId, response.IssuanceId);
        Assert.True(response.IsFulfillmentLinked);
    }

    [Fact]
    public async Task CreateAsync_FulfilledRequisitionWithoutIssuance_IsRejected()
    {
        var departmentId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();
        var requisitionLookup = new FixedRequisitionLookup(
            requisitionId,
            "Fulfilled",
            departmentId);

        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 2m,
            stockQuantity: 5m,
            accessContext: CreateAccessContext(DefaultProcessingDepartmentId),
            requisitionLookup: requisitionLookup);

        requisitionLookup.ItemQuantityRequested = 2m;
        requisitionLookup.InventoryItemId = app.InventoryItemId;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateAsync(
                new CreateDeliveryRequest
                {
                    RequisitionId = requisitionId,
                    PreparedByEmployeeId = Guid.NewGuid(),
                    Items = [
                        new CreateDeliveryItemRequest
                        {
                            InventoryItemId = app.InventoryItemId,
                            StorageLocationId = app.Location.Id,
                            QuantityPrepared = 2m
                        }
                    ]
                }));

        Assert.Contains("approved requisition", exception.Message);
    }

    [Fact]
    public async Task MarkReadyForDispatchAsync_HasGlobalAccess_BypassesDepartmentCheck()
    {
        // Arrange: user belongs to a different department but has
        // data.global.read, so the department check is bypassed.
        var otherDepartmentId = Guid.Parse(
            "00000000-0000-0000-0000-000000000002");
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 3m,
            stockQuantity: 5m,
            markReadyForDispatch: false,
            accessContext: new AccessContext(
                Guid.NewGuid(),
                Guid.NewGuid(),
                otherDepartmentId,
                [AccessPermissions.DataGlobalRead]));

        // Act
        var response = await app.Service.MarkReadyForDispatchAsync(
            app.Delivery.Id);

        // Assert
        Assert.Equal(DeliveryStatus.ReadyForDispatch, response.Status);
    }

    [Fact]
    public async Task MarkReadyForDispatchAsync_DifferentDepartmentWithoutGlobal_Denies()
    {
        // Arrange: user belongs to a different department, no global read.
        var otherDepartmentId = Guid.Parse(
            "00000000-0000-0000-0000-000000000002");
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 3m,
            stockQuantity: 5m,
            markReadyForDispatch: false,
            accessContext: new AccessContext(
                Guid.NewGuid(),
                Guid.NewGuid(),
                otherDepartmentId,
                []));

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => app.Service.MarkReadyForDispatchAsync(app.Delivery.Id));
    }

    [Fact]
    public async Task DispatchAsync_HasGlobalAccess_BypassesDepartmentCheck()
    {
        // Arrange: user belongs to a different department but has
        // data.global.read, so the department check is bypassed.
        var otherDepartmentId = Guid.Parse(
            "00000000-0000-0000-0000-000000000002");
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 3m,
            stockQuantity: 5m,
            markReadyForDispatch: true,
            accessContext: new AccessContext(
                Guid.NewGuid(),
                Guid.NewGuid(),
                otherDepartmentId,
                [AccessPermissions.DataGlobalRead]));

        // Act
        var response = await app.Service.DispatchAsync(
            app.Delivery.Id,
            app.DispatchedByEmployeeId);

        // Assert
        Assert.Equal(DeliveryStatus.Dispatched, response.Status);
    }

    [Fact]
    public async Task CancelAsync_HasGlobalAccess_BypassesDepartmentCheck()
    {
        // Arrange: user belongs to a different department but has
        // data.global.read, so the department check is bypassed.
        var otherDepartmentId = Guid.Parse(
            "00000000-0000-0000-0000-000000000002");
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 3m,
            stockQuantity: 5m,
            markReadyForDispatch: true,
            accessContext: new AccessContext(
                Guid.NewGuid(),
                Guid.NewGuid(),
                otherDepartmentId,
                [AccessPermissions.DataGlobalRead]));

        // Act
        await app.Service.CancelAsync(
            app.Delivery.Id,
            "Test cancellation");

        // Assert
        var stored = await app.GetDeliveryStatusAsync();
        Assert.Equal(DeliveryStatus.Cancelled, stored);
    }

    [Fact]
    public async Task GetByIdAsync_MissingDepartment_DeniesAccess()
    {
        // Arrange: an authenticated user without a department has no
        // department-scoped access and no global read permission.
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 3m,
            stockQuantity: 5m,
            accessContext: CreateAccessContext(departmentId: null));

        // Act
        var delivery = await app.Service.GetByIdAsync(app.Delivery.Id);

        // Assert
        Assert.Null(delivery);
    }

    [Fact]
    public async Task MarkReadyForDispatchAsync_MissingDepartment_DeniesWithAuthorizationFailure()
    {
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 3m,
            stockQuantity: 5m,
            markReadyForDispatch: false,
            accessContext: CreateAccessContext(departmentId: null));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => app.Service.MarkReadyForDispatchAsync(app.Delivery.Id));
    }

    [Fact]
    public async Task CancelAsync_MissingDepartment_DeniesWithAuthorizationFailure()
    {
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 3m,
            stockQuantity: 5m,
            accessContext: CreateAccessContext(departmentId: null));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => app.Service.CancelAsync(app.Delivery.Id, "test"));
    }

    [Fact]
    public async Task Cancel_DepartmentDenial_ReturnsForbidden()
    {
        var controller = new DeliveryController(
            new DenyingDeliveryService(),
            new StubDispatchWorkflow());

        var result = await controller.Cancel(
            Guid.NewGuid(),
            "test",
            CancellationToken.None);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
    }

    [Fact]
    public async Task ProcessingDepartment_CanReadAndCreateDeliveries()
    {
        var requisitionId = Guid.NewGuid();
        var requestingDepartmentId = Guid.NewGuid();
        var requisitionLookup = new FixedRequisitionLookup(
            requisitionId,
            "Approved",
            requestingDepartmentId);

        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 2m,
            stockQuantity: 5m,
            requisitionLookup: requisitionLookup);

        requisitionLookup.ItemQuantityRequested = 2m;
        requisitionLookup.InventoryItemId = app.InventoryItemId;

        var created = await app.Service.CreateAsync(
            new CreateDeliveryRequest
            {
                RequisitionId = requisitionId,
                PreparedByEmployeeId = Guid.NewGuid(),
                Items = [
                    new CreateDeliveryItemRequest
                    {
                        InventoryItemId = app.InventoryItemId,
                        StorageLocationId = app.Location.Id,
                        QuantityPrepared = 2m
                    }
                ]
            });

        Assert.Equal(requisitionId, created.RequisitionId);

        var byId = await app.Service.GetByIdAsync(app.Delivery.Id);
        Assert.NotNull(byId);
        Assert.Equal(app.Delivery.Id, byId.Id);

        var all = await app.Service.GetAllAsync();
        Assert.Equal(2, all.Count);
        Assert.Contains(all, delivery => delivery.Id == app.Delivery.Id);
    }

    [Fact]
    public async Task RequestingDepartment_CannotReadOrCreateDeliveries()
    {
        var requestingDepartmentId = Guid.NewGuid();
        var requisitionId = Guid.NewGuid();
        var requisitionLookup = new FixedRequisitionLookup(
            requisitionId,
            "Approved",
            requestingDepartmentId);

        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 2m,
            stockQuantity: 5m,
            accessContext: CreateAccessContext(requestingDepartmentId),
            requisitionLookup: requisitionLookup);

        Assert.Null(await app.Service.GetByIdAsync(app.Delivery.Id));
        Assert.Empty(await app.Service.GetAllAsync());

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => app.Service.CreateAsync(
                new CreateDeliveryRequest
                {
                    RequisitionId = requisitionId,
                    PreparedByEmployeeId = Guid.NewGuid(),
                    Items = [
                        new CreateDeliveryItemRequest
                        {
                            InventoryItemId = app.InventoryItemId,
                            StorageLocationId = app.Location.Id,
                            QuantityPrepared = 1m
                        }
                    ]
                }));
    }

    [Fact]
    public async Task RequestingDepartment_CannotMarkReadyDispatchOrCancel()
    {
        var requestingDepartmentId = Guid.NewGuid();
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 3m,
            stockQuantity: 5m,
            markReadyForDispatch: false,
            accessContext: CreateAccessContext(requestingDepartmentId));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => app.Service.MarkReadyForDispatchAsync(app.Delivery.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => app.Service.DispatchAsync(
                app.Delivery.Id,
                app.DispatchedByEmployeeId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => app.Service.CancelAsync(app.Delivery.Id, "test"));

        Assert.Equal(
            DeliveryStatus.Preparing,
            await app.GetDeliveryStatusAsync());
    }

    [Fact]
    public async Task GlobalAccess_CanReadDeliveries()
    {
        var otherDepartmentId = Guid.NewGuid();
        await using var app = await DeliveryDispatchTestApp.CreateAsync(
            quantityPrepared: 3m,
            stockQuantity: 5m,
            accessContext: new AccessContext(
                Guid.NewGuid(),
                Guid.NewGuid(),
                otherDepartmentId,
                [AccessPermissions.DataGlobalRead]));

        var byId = await app.Service.GetByIdAsync(app.Delivery.Id);
        Assert.NotNull(byId);
        Assert.Equal(app.Delivery.Id, byId.Id);

        var all = await app.Service.GetAllAsync();
        var delivery = Assert.Single(all);
        Assert.Equal(app.Delivery.Id, delivery.Id);
    }

    private static AccessContext CreateAccessContext(Guid? departmentId)
    {
        return new AccessContext(
            Guid.NewGuid(),
            Guid.NewGuid(),
            departmentId,
            []);
    }

    private sealed class DenyingDeliveryService : IDeliveryService
    {
        public Task<DeliveryResponse> CreateAsync(
            CreateDeliveryRequest request,
            CancellationToken cancellationToken = default)
        {
            throw new UnauthorizedAccessException("Denied.");
        }

        public Task<DeliveryResponse?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            throw new UnauthorizedAccessException("Denied.");
        }

        public Task<IReadOnlyList<DeliveryResponse>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            throw new UnauthorizedAccessException("Denied.");
        }

        public Task<DeliveryResponse> MarkReadyForDispatchAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            throw new UnauthorizedAccessException("Denied.");
        }

        public Task<DeliveryResponse> DispatchAsync(
            Guid id,
            Guid dispatchedByEmployeeId,
            CancellationToken cancellationToken = default)
        {
            throw new UnauthorizedAccessException("Denied.");
        }

        public Task CancelAsync(
            Guid id,
            string? remarks = null,
            CancellationToken cancellationToken = default)
        {
            throw new UnauthorizedAccessException("Denied.");
        }
    }

    private sealed class StubDispatchWorkflow : IDeliveryDispatchWorkflow
    {
        public Task<DeliveryResponse> DispatchAsync(
            Guid deliveryId,
            Guid dispatchedByEmployeeId,
            CancellationToken cancellationToken = default)
        {
            throw new UnauthorizedAccessException("Denied.");
        }

        public Task<bool> RecoverRequisitionFulfillmentAsync(
            Guid deliveryId,
            CancellationToken cancellationToken = default)
        {
            throw new UnauthorizedAccessException("Denied.");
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

    private sealed class FixedRequisitionLookup(
        Guid requisitionId,
        string status,
        Guid departmentId) : IRequisitionDeliveryLookup
    {
        public Guid InventoryItemId { get; set; }

        public decimal ItemQuantityRequested { get; set; }

        public Task<RequisitionDeliverySource?> GetRequisitionAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            if (id != requisitionId)
                return Task.FromResult<RequisitionDeliverySource?>(null);

            return Task.FromResult<RequisitionDeliverySource?>(
                new RequisitionDeliverySource(
                    requisitionId,
                    "CS-26-12-005",
                    status,
                    departmentId,
                    [
                        new RequisitionDeliveryItemSource(
                            InventoryItemId,
                            ItemQuantityRequested)
                    ]));
        }
    }

    private sealed class ThrowingRequisitionLookup : IRequisitionDeliveryLookup
    {
        private static readonly Guid TestDepartmentId = Guid.Parse(
            "00000000-0000-0000-0000-000000000001");

        public Task<RequisitionDeliverySource?> GetRequisitionAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
        {
            // Return a dummy requisition source for test compatibility.
            // Uses the test department ID so the DeliveryService department
            // checks can succeed.
            return Task.FromResult<RequisitionDeliverySource?>(
                new RequisitionDeliverySource(
                    requisitionId,
                    $"CS-26-12-001",
                    "Approved",
                    TestDepartmentId,
                    [new RequisitionDeliveryItemSource(Guid.NewGuid(), 5m)]));
        }
    }

    private sealed class FixedAccessContextProvider(
        AccessContext? accessContext) : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(accessContext);
        }
    }

    private sealed class FakeAccessContextProvider(
        Guid userId,
        Guid employeeId,
        Guid? departmentId,
        IReadOnlyCollection<string> permissions)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<AccessContext?>(
                new AccessContext(
                    userId,
                    employeeId,
                    departmentId,
                    permissions));
        }
    }
}
