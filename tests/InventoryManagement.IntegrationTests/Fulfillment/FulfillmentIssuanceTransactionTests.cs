using BuildingBlocks.Application.Security;
using Delivery.Infrastructure.Persistence;
using Delivery.Infrastructure.Persistence.Repositories;
using Fulfillment.Application.Contracts;
using Fulfillment.Application.DTOs;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Services;
using Fulfillment.Domain.Entities;
using Fulfillment.Infrastructure.Persistence;
using Fulfillment.Infrastructure.Persistence.Repositories;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using InventoryManagement.Api.Integrations;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Application.Services;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;
using Requisitions.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.IntegrationTests.FulfillmentTransactions;

/// <summary>
/// Runs fulfillment issuance against a real SQL Server database so the shared
/// transaction, application lock, and rollback behavior can be observed.
///
/// The tests only run when INVENTORYMANAGEMENT_FULFILLMENT_TEST_CONNECTION
/// points at a dedicated test database whose name starts with
/// "InventoryManagementDbFulfillmentTest". Any other target is refused.
/// </summary>
public class FulfillmentIssuanceTransactionTests
{
    private const string ConnectionVariable =
        "INVENTORYMANAGEMENT_FULFILLMENT_TEST_CONNECTION";

    private const string TestDatabasePrefix =
        "InventoryManagementDbFulfillmentTest";

    [Fact]
    public async Task ConcurrentIssuance_TwoDifferentRequestIds_CannotExceedPackedQuantity()
    {
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await FulfillmentTestApp.CreateAsync(
            connectionString,
            packedAndVerified: true,
            stockQuantity: 10m);

        await using var first = app.CreateAttempt();
        await using var second = app.CreateAttempt();
        var gate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var firstAttempt = Task.Run(async () =>
        {
            await gate.Task;
            return await TryIssueAsync(first.Service, app, 4m, Guid.NewGuid());
        });
        var secondAttempt = Task.Run(async () =>
        {
            await gate.Task;
            return await TryIssueAsync(second.Service, app, 4m, Guid.NewGuid());
        });

        gate.SetResult();
        var results = await Task.WhenAll(firstAttempt, secondAttempt);

        Assert.Single(results, result => result.Success);
        var failure = Assert.Single(results, result => !result.Success);
        Assert.IsType<InvalidOperationException>(failure.Error);

        Assert.Equal(6m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(6m, await app.ReadLocationBalanceAsync());
        Assert.Equal(1, await app.ReadIssuanceCountAsync());
        Assert.Equal(4m, await app.ReadFulfillmentIssuedQuantityAsync());
        Assert.Equal(1, await app.ReadInventoryIssuedEventCountAsync());
    }

    [Fact]
    public async Task ConcurrentIssuance_TwoDifferentRequestIds_WithinPackedLimit_BothSucceed()
    {
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await FulfillmentTestApp.CreateAsync(
            connectionString,
            packedAndVerified: true,
            stockQuantity: 10m);

        await using var first = app.CreateAttempt();
        await using var second = app.CreateAttempt();
        var gate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var firstAttempt = Task.Run(async () =>
        {
            await gate.Task;
            return await TryIssueAsync(first.Service, app, 3m, Guid.NewGuid());
        });
        var secondAttempt = Task.Run(async () =>
        {
            await gate.Task;
            return await TryIssueAsync(second.Service, app, 3m, Guid.NewGuid());
        });

        gate.SetResult();
        var results = await Task.WhenAll(firstAttempt, secondAttempt);

        Assert.All(results, result => Assert.True(result.Success));
        Assert.Equal(4m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(4m, await app.ReadLocationBalanceAsync());
        Assert.Equal(2, await app.ReadIssuanceCountAsync());
        Assert.Equal(6m, await app.ReadFulfillmentIssuedQuantityAsync());
        Assert.Equal(2, await app.ReadInventoryIssuedEventCountAsync());
    }

    [Fact]
    public async Task ConcurrentIssuance_SameRequestId_DeductsStockOnce_AndBothReturnSuccess()
    {
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await FulfillmentTestApp.CreateAsync(
            connectionString,
            packedAndVerified: true,
            stockQuantity: 10m);

        var requestId = Guid.NewGuid();
        await using var first = app.CreateAttempt();
        await using var second = app.CreateAttempt();
        var gate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var firstAttempt = Task.Run(async () =>
        {
            await gate.Task;
            return await TryIssueAsync(first.Service, app, 6m, requestId);
        });
        var secondAttempt = Task.Run(async () =>
        {
            await gate.Task;
            return await TryIssueAsync(second.Service, app, 6m, requestId);
        });

        gate.SetResult();
        var results = await Task.WhenAll(firstAttempt, secondAttempt);

        Assert.All(results, result => Assert.True(result.Success));
        Assert.Equal(4m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(4m, await app.ReadLocationBalanceAsync());
        Assert.Equal(1, await app.ReadIssuanceCountAsync());
        Assert.Equal(6m, await app.ReadFulfillmentIssuedQuantityAsync());
        Assert.Equal(1, await app.ReadInventoryIssuedEventCountAsync());
    }

    [Fact]
    public async Task Issuance_FulfillmentSaveFailure_RollsBackIssuanceAndInventory_ThenRetrySucceeds()
    {
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await FulfillmentTestApp.CreateAsync(
            connectionString,
            packedAndVerified: true,
            stockQuantity: 10m);
        var requestId = Guid.NewGuid();

        await using (var failing = app.CreateAttempt(failOnFulfillmentSave: true))
        {
            var failed = await TryIssueAsync(
                failing.Service,
                app,
                6m,
                requestId);

            Assert.False(failed.Success);
            Assert.IsType<InvalidOperationException>(failed.Error);
        }

        Assert.Equal(10m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(10m, await app.ReadLocationBalanceAsync());
        Assert.Equal(0, await app.ReadIssuanceCountAsync());
        Assert.Equal(0m, await app.ReadFulfillmentIssuedQuantityAsync());
        Assert.Equal(0, await app.ReadInventoryIssuedEventCountAsync());
        Assert.Equal(0m, await app.ReadRequisitionFulfilledQuantityAsync());

        await using var retry = app.CreateAttempt();
        var retried = await TryIssueAsync(retry.Service, app, 6m, requestId);

        Assert.True(retried.Success);
        Assert.Equal(4m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(4m, await app.ReadLocationBalanceAsync());
        Assert.Equal(1, await app.ReadIssuanceCountAsync());
        Assert.Equal(6m, await app.ReadFulfillmentIssuedQuantityAsync());
        Assert.Equal(6m, await app.ReadRequisitionFulfilledQuantityAsync());
    }

    [Fact]
    public async Task ConcurrentPackage_SameRequestId_ReturnsExistingPackageWithoutDuplicatePacking()
    {
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await FulfillmentTestApp.CreateAsync(
            connectionString,
            packedAndVerified: false,
            stockQuantity: 10m);

        var request = new CreateFulfillmentPackageRequest
        {
            RequestId = Guid.NewGuid(),
            Items =
            [
                new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = app.RequisitionItemId,
                    QuantityPacked = 3m
                }
            ]
        };

        await using var first = app.CreateAttempt();
        await using var second = app.CreateAttempt();
        var gate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var firstAttempt = Task.Run(async () =>
        {
            await gate.Task;
            return await TryPackageAsync(first.Service, app, request);
        });
        var secondAttempt = Task.Run(async () =>
        {
            await gate.Task;
            return await TryPackageAsync(second.Service, app, request);
        });

        gate.SetResult();
        var results = await Task.WhenAll(firstAttempt, secondAttempt);

        Assert.All(results, result => Assert.True(result.Success));
        Assert.Equal(3m, await app.ReadFulfillmentPackedQuantityAsync());
        Assert.Equal(1, await app.ReadPackageCountAsync());
    }

    private static async Task<AttemptResult> TryIssueAsync(
        FulfillmentService service,
        FulfillmentTestApp app,
        decimal quantity,
        Guid requestId)
    {
        try
        {
            var details = await service.IssueAsync(
                app.FulfillmentId,
                new IssueFulfillmentRequest
                {
                    RequestId = requestId,
                    Items =
                    [
                        new IssueFulfillmentItemRequest
                        {
                            RequisitionItemId = app.RequisitionItemId,
                            QuantityIssued = quantity
                        }
                    ]
                },
                app.ProcessingEmployeeId);

            return new AttemptResult(true, details, null);
        }
        catch (Exception exception)
            when (exception is InvalidOperationException
                  or FulfillmentConflictException
                  or KeyNotFoundException)
        {
            return new AttemptResult(false, null, exception);
        }
    }

    private static async Task<AttemptResult> TryPackageAsync(
        FulfillmentService service,
        FulfillmentTestApp app,
        CreateFulfillmentPackageRequest request)
    {
        try
        {
            var details = await service.CreatePackageAsync(
                app.FulfillmentId,
                request,
                app.ProcessingEmployeeId);

            return new AttemptResult(true, details, null);
        }
        catch (Exception exception)
            when (exception is InvalidOperationException
                  or FulfillmentConflictException
                  or KeyNotFoundException)
        {
            return new AttemptResult(false, null, exception);
        }
    }

    [Fact]
    public async Task Receiving_ReplaysConcurrentReceiptAndRollsBackFailedRestock()
    {
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await FulfillmentTestApp.CreateAsync(connectionString, packedAndVerified: true, stockQuantity: 10m);
        await using var issuing = app.CreateAttempt();
        Assert.True((await TryIssueAsync(issuing.Service, app, 6m, Guid.NewGuid())).Success);

        var source = await app.CreateDispatchedDeliveryAsync();
        var delivery = source.Delivery;
        var itemId = delivery.Items.Single().Id;
        var receipt = new ReceiveDeliveryRequest(Guid.NewGuid(), app.RequesterId, [new(itemId, 4m)], "Partial receipt");

        await using var first = app.CreateAttempt(receivingSource: source);
        await using var second = app.CreateAttempt(receivingSource: source);
        var receipts = await Task.WhenAll(first.Receiving!.ReceiveAsync(delivery.Id, receipt, CancellationToken.None),
            second.Receiving!.ReceiveAsync(delivery.Id, receipt, CancellationToken.None));
        Assert.Equal(Assert.Single(receipts[0].Receipts).Id, Assert.Single(receipts[1].Receipts).Id);
        Assert.Equal(4m, receipts[0].Delivery.ReceivedQuantity);
        Assert.Equal(4m, await app.ReadAggregateBalanceAsync());

        await Assert.ThrowsAsync<FulfillmentConflictException>(() => first.Receiving.ReceiveAsync(delivery.Id,
            receipt with { RequestId = Guid.NewGuid(), Items = [new(itemId, 3m)] }, CancellationToken.None));

        var physicalReturn = new RecordDeliveryReturnRequest(Guid.NewGuid(), itemId, 1m, "Hold for inspection", null, false);
        var recorded = await first.Receiving.ReturnAsync(delivery.Id, physicalReturn, CancellationToken.None);
        Assert.Null(Assert.Single(recorded.Returns).WarehouseReturnId);
        Assert.Equal(4m, await app.ReadLocationBalanceAsync());

        var restock = new RecordDeliveryReturnRequest(Guid.NewGuid(), itemId, 2m, "Unopened", app.LocationId, true);
        await using (var fails = app.CreateAttempt(receivingSource: source, failOnReceivingSave: true))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                fails.Receiving!.ReturnAsync(delivery.Id, restock, CancellationToken.None));
        }
        Assert.Equal(4m, await app.ReadLocationBalanceAsync());
        Assert.Single((await second.Receiving.GetByIdAsync(delivery.Id, CancellationToken.None)).Returns);

        var restored = await second.Receiving.ReturnAsync(delivery.Id, restock, CancellationToken.None);
        Assert.Single(restored.Returns, returned => returned.WarehouseReturnId.HasValue);
        Assert.Equal(6m, await app.ReadLocationBalanceAsync());
        await first.Receiving.ReturnAsync(delivery.Id, restock, CancellationToken.None);
        Assert.Equal(6m, await app.ReadLocationBalanceAsync());
        Assert.Equal(4m, (await app.ReadFulfillmentAsync()).Items.Single().ReceivedQuantity);
    }

    private static bool TryGetConnectionString(out string connectionString)
    {
        connectionString =
            Environment.GetEnvironmentVariable(ConnectionVariable) ?? string.Empty;

        if (string.IsNullOrWhiteSpace(connectionString))
            return false;

        var databaseName =
            new SqlConnectionStringBuilder(connectionString).InitialCatalog;

        if (!databaseName.StartsWith(
                TestDatabasePrefix,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The fulfillment test database name must start with " +
                $"'{TestDatabasePrefix}'. '{databaseName}' is refused.");
        }

        return true;
    }

    private sealed record AttemptResult(
        bool Success,
        FulfillmentDetailsResponse? Details,
        Exception? Error);

    private sealed class FulfillmentTestApp : IAsyncDisposable
    {
        private static int _requisitionSequence;

        private readonly string _connectionString;

        private FulfillmentTestApp(
            string connectionString,
            Guid requisitionId,
            string requisitionNumber,
            Guid requisitionItemId,
            Guid inventoryItemId,
            Guid locationId,
            Guid fulfillmentId,
            Guid requestingDepartmentId,
            Guid processingDepartmentId,
            Guid requesterId,
            Guid processingEmployeeId,
            Guid warehouseId,
            DateTime approvedAtUtc)
        {
            _connectionString = connectionString;
            RequisitionId = requisitionId;
            RequisitionNumber = requisitionNumber;
            RequisitionItemId = requisitionItemId;
            InventoryItemId = inventoryItemId;
            LocationId = locationId;
            FulfillmentId = fulfillmentId;
            RequestingDepartmentId = requestingDepartmentId;
            ProcessingDepartmentId = processingDepartmentId;
            RequesterId = requesterId;
            ProcessingEmployeeId = processingEmployeeId;
            WarehouseId = warehouseId;
            ApprovedAtUtc = approvedAtUtc;
        }

        public Guid RequisitionId { get; }
        public string RequisitionNumber { get; }
        public Guid RequisitionItemId { get; }
        public Guid InventoryItemId { get; }
        public Guid LocationId { get; }
        public Guid FulfillmentId { get; }
        public Guid RequestingDepartmentId { get; }
        public Guid ProcessingDepartmentId { get; }
        public Guid RequesterId { get; }
        public Guid ProcessingEmployeeId { get; }
        public Guid WarehouseId { get; }
        public DateTime ApprovedAtUtc { get; }

        public static async Task<FulfillmentTestApp> CreateAsync(
            string connectionString,
            bool packedAndVerified,
            decimal stockQuantity)
        {
            var requisitionsDb = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseSqlServer(connectionString)
                    .Options);
            var inventoryDb = new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseSqlServer(connectionString)
                    .Options);
            var deliveryDb = new DeliveryDbContext(
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseSqlServer(connectionString)
                    .Options);
            var fulfillmentDb = new FulfillmentDbContext(
                new DbContextOptionsBuilder<FulfillmentDbContext>()
                    .UseSqlServer(connectionString)
                    .Options);

            await using (requisitionsDb)
            await using (inventoryDb)
            await using (deliveryDb)
            await using (fulfillmentDb)
            {
                if (!await requisitionsDb.Database.CanConnectAsync())
                    await requisitionsDb.Database.EnsureCreatedAsync();

                await EnsureModuleTablesAsync(
                    requisitionsDb,
                    "Requisitions",
                    requisitionsDb.Database);
                await EnsureModuleTablesAsync(
                    inventoryDb,
                    "InventoryItems",
                    inventoryDb.Database);
                await EnsureModuleTablesAsync(
                    deliveryDb,
                    "Deliveries",
                    deliveryDb.Database);
                await EnsureModuleTablesAsync(
                    fulfillmentDb,
                    "FulfillmentRecords",
                    fulfillmentDb.Database);

                var inventoryService = new InventoryService(
                    new InventoryRepository(inventoryDb),
                    new SealedItemUsageLookup(),
                    InventoryAccessTestData.Provider());

                var suffix = Guid.NewGuid().ToString("N")[..8];

                var warehouse = await inventoryService.CreateWarehouseAsync(
                    new CreateWarehouseRequest($"WH-{suffix}", "Fulfillment Test Warehouse"));
                var category = new InventoryCategory($"CAT-{suffix}", "Category");
                var unit = new UnitOfMeasure($"PCS-{suffix}", "Pieces");
                inventoryDb.InventoryCategories.Add(category);
                inventoryDb.UnitsOfMeasure.Add(unit);
                await inventoryDb.SaveChangesAsync();

                var item = await inventoryService.CreateItemAsync(
                    new CreateInventoryItemRequest(
                        $"ITEM-{suffix}",
                        "Fulfillment Test Item",
                        category.Id,
                        unit.Id,
                        null,
                        0m));
                var location = await inventoryService.CreateStorageLocationAsync(
                    new CreateStorageLocationRequest(
                        warehouse.Id,
                        $"LOC-{suffix}",
                        "Fulfillment Test Location"));
                await inventoryService.ReceiveStockAtLocationAsync(
                    new ReceiveStockAtLocationRequest(
                        item.Id,
                        location.Id,
                        stockQuantity,
                        $"OPEN-{suffix}"));

                var requestingDepartmentId = Guid.NewGuid();
                var processingDepartmentId = Guid.NewGuid();
                var requesterId = Guid.NewGuid();
                var processingEmployeeId = Guid.NewGuid();
                var approvedAtUtc = DateTime.UtcNow.AddMinutes(-5);
                var sequence = Interlocked.Increment(ref _requisitionSequence);
                var requisitionNumber =
                    $"CS-26-12-{(sequence % 1000):000}";

                var requisition = new Requisition(
                    requesterId,
                    requestingDepartmentId,
                    Guid.NewGuid(),
                    "Fulfillment transaction test");
                requisition.AssignRequisitionNumber(requisitionNumber);
                var requisitionItem = new RequisitionItem(
                    requisition.Id,
                    Guid.NewGuid(),
                    item.Id,
                    10m,
                    1m);
                requisition.AddItem(requisitionItem);
                requisition.Submit();
                requisition.Approve();

                requisitionsDb.Requisitions.Add(requisition);
                await requisitionsDb.SaveChangesAsync();

                var record = new FulfillmentRecord(
                    requisition.Id,
                    requisition.RequisitionNumber,
                    requestingDepartmentId,
                    requesterId,
                    processingDepartmentId,
                    approvedAtUtc,
                    processingEmployeeId,
                    [(requisitionItem.Id, item.Id, 10m)]);
                record.AllocateItem(requisitionItem.Id, 6m);
                record.PrepareItem(
                    requisitionItem.Id,
                    6m,
                    warehouse.Id,
                    location.Id,
                    processingEmployeeId);

                if (packedAndVerified)
                {
                    record.CreatePackage(
                        Guid.NewGuid(),
                        "PKG-SEED",
                        processingEmployeeId,
                        new Dictionary<Guid, decimal>
                        {
                            [requisitionItem.Id] = 6m
                        });
                    record.MarkVerified(processingEmployeeId);
                }

                fulfillmentDb.FulfillmentRecords.Add(record);
                await fulfillmentDb.SaveChangesAsync();

                return new FulfillmentTestApp(
                    connectionString,
                    requisition.Id,
                    requisition.RequisitionNumber,
                    requisitionItem.Id,
                    item.Id,
                    location.Id,
                    record.Id,
                    requestingDepartmentId,
                    processingDepartmentId,
                    requesterId,
                    processingEmployeeId,
                    warehouse.Id,
                    approvedAtUtc);
            }
        }

        public async Task<SealedReceivingSource> CreateDispatchedDeliveryAsync()
        {
            await using var requisitionsDb = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>().UseSqlServer(_connectionString).Options);
            await using var deliveryDb = new DeliveryDbContext(
                new DbContextOptionsBuilder<DeliveryDbContext>().UseSqlServer(_connectionString).Options);
            var issuance = await requisitionsDb.RequisitionIssuances.AsNoTracking().Include(row => row.Items)
                .SingleAsync(row => row.RequisitionId == RequisitionId);
            var delivery = new global::Delivery.Domain.Entities.Delivery($"DEL-{Guid.NewGuid():N}", RequisitionId, ProcessingEmployeeId);
            delivery.LinkToIssuance(issuance.Id);
            delivery.AddItem(new global::Delivery.Domain.Entities.DeliveryItem(InventoryItemId, LocationId, 6m));
            delivery.MarkReadyForDispatch(ProcessingEmployeeId);
            delivery.Dispatch(ProcessingEmployeeId);
            deliveryDb.Add(delivery);
            await deliveryDb.SaveChangesAsync();

            var source = new ReceivingDelivery(delivery.Id, delivery.DeliveryNumber, RequisitionId, RequisitionNumber,
                "Requesting office", FulfillmentId, issuance.Id, delivery.DispatchedAtUtc, true,
                delivery.Items.Select(item => new ReceivingDeliveryLine(item.Id, item.InventoryItemId, item.StorageLocationId,
                    item.QuantityPrepared)).ToArray());
            return new SealedReceivingSource(source, new ReceivingIssuance(issuance.Id, RequisitionId,
                issuance.IssuanceNumber, "Issued", issuance.Items.Select(item => new ReceivingIssuanceLine(
                    item.Id, item.RequisitionItemId, item.InventoryItemId, item.StorageLocationId, item.QuantityIssued,
                    "Paper", "reams", "A01")).ToArray()), RequesterId, RequestingDepartmentId);
        }

        public Attempt CreateAttempt(bool failOnFulfillmentSave = false,
            SealedReceivingSource? receivingSource = null, bool failOnReceivingSave = false)
        {
            var fulfillmentDb = new FulfillmentDbContext(
                new DbContextOptionsBuilder<FulfillmentDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);
            var requisitionsDb = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);
            var inventoryDb = new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);
            var deliveryDb = new DeliveryDbContext(
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);

            var inventoryService = new InventoryService(
                new InventoryRepository(inventoryDb),
                new SealedItemUsageLookup(),
                InventoryAccessTestData.Provider());

            var processingDirectory = new SealedProcessingDepartment(
                ProcessingDepartmentId);
            var accessProvider = new SealedAccessContextProvider(
                new AccessContext(
                    Guid.NewGuid(),
                    ProcessingEmployeeId,
                    ProcessingDepartmentId,
                    [
                        "fulfillment.read",
                        "fulfillment.accept",
                        "fulfillment.prepare",
                        "fulfillment.verify",
                        "fulfillment.issue",
                        "fulfillment.receive",
                        "requisitions.returns.create"
                    ]));

            var issuanceService = new RequisitionIssuanceService(
                new RequisitionRepository(requisitionsDb),
                new RequisitionIssuanceRepository(requisitionsDb),
                new RequisitionIssuanceInventoryService(
                    inventoryService,
                    new DeliveryRepository(deliveryDb)),
                new RequisitionIssuanceUnitOfWork(requisitionsDb, inventoryDb),
                new SealedRequisitionOrganizationDirectory(),
                new SealedRequisitionApprovalSummaryProvider(),
                accessProvider,
                processingDirectory);

            IFulfillmentRepository repository =
                new FulfillmentRepository(fulfillmentDb);
            if (failOnFulfillmentSave)
                repository = new FailingSaveFulfillmentRepository(repository);

            var service = new FulfillmentService(
                repository,
                processingDirectory,
                new SealedFulfillmentRequisitionSource(BuildSource()),
                new SealedFulfillmentApprovalLookup(BuildApproval()),
                new SealedFulfillmentOrganizationDirectory(),
                new FulfillmentInventoryService(inventoryService),
                new FulfillmentIssuanceGateway(issuanceService),
                new FulfillmentIssuanceUnitOfWork(
                    fulfillmentDb,
                    requisitionsDb,
                    inventoryDb),
                new SealedFulfillmentDeliveryLookup(),
                new SealedFulfillmentDashboardInventorySource(),
                new ReceivingRepository(fulfillmentDb),
                (IReceivingDeliverySource?)receivingSource ??
                    new EmptyReceivingDeliverySource(),
                accessProvider);

            FulfillmentReceivingService? receiving = null;
            if (receivingSource is not null)
            {
                IReceivingRepository receivingRepository = new ReceivingRepository(fulfillmentDb);
                if (failOnReceivingSave)
                    receivingRepository = new FailingReceivingSave(receivingRepository);

                var warehouseReturn = new RequisitionIssuanceReturnService(
                    new RequisitionIssuanceRepository(requisitionsDb),
                    new RequisitionIssuanceReturnRepository(requisitionsDb),
                    new RequisitionIssuanceCorrectionRepository(requisitionsDb),
                    new RequisitionReturnNumberSequenceRepository(requisitionsDb),
                    new RequisitionIssuanceInventoryService(inventoryService, new DeliveryRepository(deliveryDb)),
                    new RequisitionIssuanceUnitOfWork(requisitionsDb, inventoryDb),
                    processingDirectory, receivingSource, accessProvider);

                receiving = new FulfillmentReceivingService(receivingRepository, repository, receivingSource,
                    new FulfillmentIssuanceUnitOfWork(fulfillmentDb, requisitionsDb, inventoryDb),
                    processingDirectory, accessProvider, receivingSource, new FulfillmentInventoryService(inventoryService),
                    new ReceivingStockReturn(warehouseReturn), new SealedFulfillmentRequisitionSource(BuildSource()));
            }

            return new Attempt(
                service,
                receiving,
                fulfillmentDb,
                requisitionsDb,
                inventoryDb,
                deliveryDb);
        }

        private FulfillmentRequisitionSource BuildSource()
        {
            return new FulfillmentRequisitionSource(
                RequisitionId,
                RequisitionNumber,
                "FulfillmentInProgress",
                RequestingDepartmentId,
                RequesterId,
                ApprovedAtUtc.AddDays(-1),
                "Fulfillment transaction test",
                [
                    new FulfillmentRequisitionItemSource(
                        RequisitionItemId,
                        InventoryItemId,
                        10m,
                        0m)
                ]);
        }

        private FulfillmentApprovalInfo BuildApproval()
        {
            return new FulfillmentApprovalInfo(
                RequisitionId,
                true,
                false,
                ApprovedAtUtc,
                []);
        }

        public async Task<decimal> ReadAggregateBalanceAsync()
        {
            await using var db = CreateInventoryContext();
            return await db.InventoryStockBalances
                .AsNoTracking()
                .Where(x => x.InventoryItemId == InventoryItemId)
                .Select(x => x.QuantityOnHand)
                .SingleAsync();
        }

        public async Task<decimal> ReadLocationBalanceAsync()
        {
            await using var db = CreateInventoryContext();
            return await db.InventoryLocationStockBalances
                .AsNoTracking()
                .Where(x =>
                    x.InventoryItemId == InventoryItemId &&
                    x.StorageLocationId == LocationId)
                .Select(x => x.QuantityOnHand)
                .SingleAsync();
        }

        public async Task<int> ReadIssuanceCountAsync()
        {
            await using var db = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);
            return await db.RequisitionIssuances
                .AsNoTracking()
                .CountAsync(x => x.RequisitionId == RequisitionId);
        }

        public async Task<decimal> ReadRequisitionFulfilledQuantityAsync()
        {
            await using var db = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);
            return await db.RequisitionItems
                .AsNoTracking()
                .Where(x => x.Id == RequisitionItemId)
                .Select(x => x.FulfilledQuantity)
                .SingleAsync();
        }

        public async Task<FulfillmentRecord> ReadFulfillmentAsync()
        {
            await using var db = new FulfillmentDbContext(
                new DbContextOptionsBuilder<FulfillmentDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);
            return await db.FulfillmentRecords
                .AsNoTracking()
                .Include(x => x.Items)
                .Include(x => x.Events)
                .Include(x => x.Packages)
                    .ThenInclude(x => x.Items)
                .SingleAsync(x => x.Id == FulfillmentId);
        }

        public async Task<decimal> ReadFulfillmentIssuedQuantityAsync()
        {
            var record = await ReadFulfillmentAsync();
            return record.Items.Single().IssuedQuantity;
        }

        public async Task<decimal> ReadRequisitionFulfilledQuantityInFulfillmentAsync()
        {
            var record = await ReadFulfillmentAsync();
            return record.Items.Single().IssuedQuantity;
        }

        public async Task<decimal> ReadFulfillmentPackedQuantityAsync()
        {
            var record = await ReadFulfillmentAsync();
            return record.Items.Single().PackedQuantity;
        }

        public async Task<int> ReadInventoryIssuedEventCountAsync()
        {
            var record = await ReadFulfillmentAsync();
            return record.Events.Count(evt =>
                evt.EventType == Fulfillment.Domain.Enums.FulfillmentEventType.InventoryIssued);
        }

        public async Task<int> ReadPackageCountAsync()
        {
            var record = await ReadFulfillmentAsync();
            return record.Packages.Count;
        }

        private InventoryDbContext CreateInventoryContext()
        {
            return new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);
        }

        private static async Task EnsureModuleTablesAsync(
            DbContext context,
            string markerTable,
            DatabaseFacade database)
        {
            var tableCount = await database
                .SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS [Value] FROM sys.tables " +
                    "WHERE [name] = {0}",
                    markerTable)
                .SingleAsync();

            if (tableCount > 0)
                return;

            foreach (var batch in SplitBatches(
                         context.Database.GenerateCreateScript()))
            {
                await database.ExecuteSqlRawAsync(batch);
            }
        }

        private static IEnumerable<string> SplitBatches(string script)
        {
            var batch = new List<string>();

            foreach (var line in script.Split('\n'))
            {
                var trimmed = line.Trim();

                if (trimmed.Equals("GO", StringComparison.OrdinalIgnoreCase))
                {
                    if (batch.Count > 0)
                    {
                        yield return string.Join('\n', batch);
                        batch.Clear();
                    }

                    continue;
                }

                batch.Add(line);
            }

            if (batch.Count > 0)
                yield return string.Join('\n', batch);
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Attempt : IAsyncDisposable
    {
        private readonly FulfillmentDbContext _fulfillmentDb;
        private readonly RequisitionsDbContext _requisitionsDb;
        private readonly InventoryDbContext _inventoryDb;
        private readonly DeliveryDbContext _deliveryDb;

        public Attempt(
            FulfillmentService service,
            FulfillmentReceivingService? receiving,
            FulfillmentDbContext fulfillmentDb,
            RequisitionsDbContext requisitionsDb,
            InventoryDbContext inventoryDb,
            DeliveryDbContext deliveryDb)
        {
            Service = service;
            Receiving = receiving;
            _fulfillmentDb = fulfillmentDb;
            _requisitionsDb = requisitionsDb;
            _inventoryDb = inventoryDb;
            _deliveryDb = deliveryDb;
        }

        public FulfillmentService Service { get; }
        public FulfillmentReceivingService? Receiving { get; }

        public async ValueTask DisposeAsync()
        {
            await _fulfillmentDb.DisposeAsync();
            await _inventoryDb.DisposeAsync();
            await _deliveryDb.DisposeAsync();
            await _requisitionsDb.DisposeAsync();
        }
    }

    private sealed class SealedReceivingSource(
        ReceivingDelivery delivery, ReceivingIssuance issuance, Guid requesterId, Guid departmentId)
        : IReceivingDeliverySource, IFulfillmentOrganizationDirectory, IDeliveryReturnScope
    {
        public ReceivingDelivery Delivery => delivery;

        public Task<IReadOnlyList<ReceivingDelivery>> GetDispatchedAsync(CancellationToken token, Guid? requisitionId = null) =>
            Task.FromResult<IReadOnlyList<ReceivingDelivery>>(
                requisitionId is null || delivery.RequisitionId == requisitionId ? [delivery] : []);

        public Task<ReceivingDelivery?> GetByIdAsync(Guid id, CancellationToken token) =>
            Task.FromResult<ReceivingDelivery?>(id == delivery.Id ? delivery : null);

        public Task<ReceivingIssuance?> GetIssuanceAsync(Guid id, CancellationToken token) =>
            Task.FromResult<ReceivingIssuance?>(id == issuance.Id ? issuance : null);

        public Task<bool> HasDeliveryAsync(Guid issuanceId, CancellationToken token) =>
            Task.FromResult(issuanceId == issuance.Id);

        public Task<IReadOnlyList<ReceivingEmployee>> GetActiveReceiversAsync(CancellationToken token) =>
            Task.FromResult<IReadOnlyList<ReceivingEmployee>>(
                [new ReceivingEmployee(requesterId, "Receiving employee", departmentId, "Requesting office")]);

        public Task<IReadOnlyDictionary<Guid, FulfillmentEmployeeInfo>> GetEmployeesAsync(
            IReadOnlyCollection<Guid> ids, CancellationToken token) =>
            Task.FromResult<IReadOnlyDictionary<Guid, FulfillmentEmployeeInfo>>(new Dictionary<Guid, FulfillmentEmployeeInfo>
            {
                [requesterId] = new(requesterId, "EMP-01", "Receiving employee", departmentId, true)
            });

        public Task<IReadOnlyDictionary<Guid, FulfillmentDepartmentInfo>> GetDepartmentsAsync(
            IReadOnlyCollection<Guid> ids, CancellationToken token) =>
            Task.FromResult<IReadOnlyDictionary<Guid, FulfillmentDepartmentInfo>>(new Dictionary<Guid, FulfillmentDepartmentInfo>
            {
                [departmentId] = new(departmentId, "REQ", "Requesting office", true)
            });
    }

    private sealed class FailingReceivingSave(IReceivingRepository inner) : IReceivingRepository
    {
        public Task<ReceivingLedger> GetAsync(IReadOnlyCollection<Guid> requisitionIds, CancellationToken token) =>
            inner.GetAsync(requisitionIds, token);
        public void Add(DeliveryReceipt receipt) => inner.Add(receipt);
        public void Add(DeliveryReceivingException exception) => inner.Add(exception);
        public void Add(DeliveryReceivingReturn returned) => inner.Add(returned);
        public Task SaveChangesAsync(CancellationToken token) =>
            throw new InvalidOperationException("Receiving save failed.");
    }

    private sealed class FailingSaveFulfillmentRepository : IFulfillmentRepository
    {
        private readonly IFulfillmentRepository _inner;

        public FailingSaveFulfillmentRepository(IFulfillmentRepository inner)
        {
            _inner = inner;
        }

        public Task AddAsync(
            FulfillmentRecord record,
            CancellationToken cancellationToken = default) =>
            _inner.AddAsync(record, cancellationToken);

        public Task<FulfillmentRecord?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            _inner.GetByIdAsync(id, cancellationToken);

        public Task<Guid?> GetRequisitionIdByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            _inner.GetRequisitionIdByIdAsync(id, cancellationToken);

        public Task<FulfillmentRecord?> ReloadByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            _inner.ReloadByIdAsync(id, cancellationToken);

        public Task<FulfillmentRecord?> GetByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            _inner.GetByRequisitionIdAsync(requisitionId, cancellationToken);

        public Task<IReadOnlyCollection<FulfillmentRecord>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            _inner.GetAllAsync(cancellationToken);

        public Task<IReadOnlyCollection<FulfillmentRecord>>
            GetByRequisitionIdsAsync(
                IReadOnlyCollection<Guid> requisitionIds,
                CancellationToken cancellationToken = default) =>
            _inner.GetByRequisitionIdsAsync(requisitionIds, cancellationToken);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException(
                "Simulated fulfillment save failure after issuance began.");
        }
    }

    private sealed class SealedAccessContextProvider(AccessContext accessContext)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<AccessContext?>(accessContext);
    }

    private sealed class SealedProcessingDepartment(Guid departmentId)
        : Requisitions.Application.Contracts.IProcessingDepartmentDirectory,
          Fulfillment.Application.Contracts.IProcessingDepartmentDirectory
    {
        public Task<Guid?> GetProcessingDepartmentIdAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Guid?>(departmentId);
    }

    private sealed class SealedRequisitionOrganizationDirectory
        : IRequisitionOrganizationDirectory
    {
        public Task<IReadOnlyDictionary<Guid, RequisitionEmployeeInfo>>
            GetEmployeesAsync(
                IReadOnlyCollection<Guid> employeeIds,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, RequisitionEmployeeInfo>>(
                new Dictionary<Guid, RequisitionEmployeeInfo>());

        public Task<IReadOnlyDictionary<Guid, RequisitionDepartmentInfo>>
            GetDepartmentsAsync(
                IReadOnlyCollection<Guid> departmentIds,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, RequisitionDepartmentInfo>>(
                new Dictionary<Guid, RequisitionDepartmentInfo>());
    }

    private sealed class SealedRequisitionApprovalSummaryProvider
        : IRequisitionApprovalSummaryProvider
    {
        public Task<IReadOnlyDictionary<Guid, RequisitionApprovalSummary>>
            GetSummariesAsync(
                IReadOnlyCollection<Guid> requisitionIds,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, RequisitionApprovalSummary>>(
                new Dictionary<Guid, RequisitionApprovalSummary>());

        public Task<bool> IsAssignedApproverAsync(
            Guid requisitionId,
            Guid employeeId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    private sealed class SealedFulfillmentRequisitionSource(
        FulfillmentRequisitionSource source) : IFulfillmentRequisitionSource
    {
        public Task<IReadOnlyCollection<FulfillmentRequisitionSource>>
            GetApprovedRequisitionsAsync(
                CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<FulfillmentRequisitionSource>>(
                [source]);

        public Task<FulfillmentRequisitionSource?> GetRequisitionAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<FulfillmentRequisitionSource?>(
                requisitionId == source.RequisitionId ? source : null);
    }

    private sealed class SealedFulfillmentApprovalLookup(
        FulfillmentApprovalInfo approval) : IFulfillmentApprovalLookup
    {
        public Task<IReadOnlyDictionary<Guid, FulfillmentApprovalInfo>>
            GetApprovalsAsync(
                IReadOnlyCollection<Guid> requisitionIds,
                CancellationToken cancellationToken = default)
        {
            var result = new Dictionary<Guid, FulfillmentApprovalInfo>();
            if (requisitionIds.Contains(approval.RequisitionId))
                result[approval.RequisitionId] = approval;
            return Task.FromResult<
                IReadOnlyDictionary<Guid, FulfillmentApprovalInfo>>(result);
        }
    }

    private sealed class SealedFulfillmentOrganizationDirectory
        : IFulfillmentOrganizationDirectory
    {
        public Task<IReadOnlyDictionary<Guid, FulfillmentDepartmentInfo>>
            GetDepartmentsAsync(
                IReadOnlyCollection<Guid> departmentIds,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, FulfillmentDepartmentInfo>>(
                new Dictionary<Guid, FulfillmentDepartmentInfo>());

        public Task<IReadOnlyDictionary<Guid, FulfillmentEmployeeInfo>>
            GetEmployeesAsync(
                IReadOnlyCollection<Guid> employeeIds,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, FulfillmentEmployeeInfo>>(
                new Dictionary<Guid, FulfillmentEmployeeInfo>());
    }

    private sealed class SealedFulfillmentDeliveryLookup
        : IFulfillmentDeliveryLookup
    {
        public Task<IReadOnlyCollection<FulfillmentDeliveryProgress>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<FulfillmentDeliveryProgress>>(
                Array.Empty<FulfillmentDeliveryProgress>());

        public Task<IReadOnlyCollection<FulfillmentDeliveryProgress>>
            GetByRequisitionIdsAsync(
                IReadOnlyCollection<Guid> requisitionIds,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<FulfillmentDeliveryProgress>>(
                Array.Empty<FulfillmentDeliveryProgress>());
    }

    private sealed class SealedFulfillmentDashboardInventorySource
        : IFulfillmentDashboardInventorySource
    {
        public Task<FulfillmentDashboardInventoryResponse> GetAsync(
            Guid? requestingDepartmentId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new FulfillmentDashboardInventoryResponse(
                TotalItems: 0,
                TotalStockBalances: 0,
                LowStockItems: 0,
                OutOfStockItems: 0,
                TotalQuantityOnHand: 0m,
                RecentStockMovements: [],
                RecentRequisitions: []));
    }

    private sealed class EmptyReceivingDeliverySource : IReceivingDeliverySource
    {
        public Task<IReadOnlyList<ReceivingDelivery>> GetDispatchedAsync(
            CancellationToken token, Guid? requisitionId = null) =>
            Task.FromResult<IReadOnlyList<ReceivingDelivery>>([]);

        public Task<ReceivingDelivery?> GetByIdAsync(
            Guid id,
            CancellationToken token) =>
            Task.FromResult<ReceivingDelivery?>(null);

        public Task<ReceivingIssuance?> GetIssuanceAsync(
            Guid id,
            CancellationToken token) =>
            Task.FromResult<ReceivingIssuance?>(null);

        public Task<IReadOnlyList<ReceivingEmployee>> GetActiveReceiversAsync(
            CancellationToken token) =>
            Task.FromResult<IReadOnlyList<ReceivingEmployee>>([]);
    }

    private sealed class SealedItemUsageLookup : IInventoryItemUsageLookup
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
