using Delivery.Application.Contracts;
using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Delivery.Application.Services;
using BuildingBlocks.Application.Security;
using Delivery.Infrastructure.Persistence;
using Delivery.Infrastructure.Persistence.Repositories;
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
using DeliveryEntity = Delivery.Domain.Entities.Delivery;
using DeliveryItemEntity = Delivery.Domain.Entities.DeliveryItem;
using DeliveryStatus = Delivery.Domain.Enums.DeliveryStatus;

namespace InventoryManagement.IntegrationTests.Delivery;

/// <summary>
/// Runs the delivery dispatch against a real SQL Server database so the shared
/// transaction and rollback behaviour can be observed.
///
/// The tests only run when INVENTORYMANAGEMENT_DISPATCH_TEST_CONNECTION points
/// at a dedicated test database whose name starts with
/// "InventoryManagementDbDispatchTest". Any other target is refused so that
/// development or production data is never touched.
/// </summary>
public class DeliveryDispatchTransactionTests
{
    private const string ConnectionVariable =
        "INVENTORYMANAGEMENT_DISPATCH_TEST_CONNECTION";

    private const string TestDatabasePrefix =
        "InventoryManagementDbDispatchTest";

    [Fact]
    public async Task DispatchAsync_RealDatabase_CommitsStockAndStatusTogether()
    {
        // Arrange
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await DispatchTestApp.CreateAsync(
            connectionString,
            quantityPrepared: 3m,
            stockQuantity: 5m);

        // Act
        var response = await app.Service.DispatchAsync(
            app.Delivery.Id);

        // Assert
        Assert.Equal(DeliveryStatus.Dispatched, response.Status);

        // Read with fresh contexts so the assertions come from the database.
        Assert.Equal(2m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(2m, await app.ReadLocationBalanceAsync());
        Assert.Equal(
            DeliveryStatus.Dispatched,
            await app.ReadDeliveryStatusAsync());
    }

    [Fact]
    public async Task DispatchAsync_DeliverySaveFails_RollsBackStockDeduction()
    {
        // Arrange
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await DispatchTestApp.CreateAsync(
            connectionString,
            quantityPrepared: 3m,
            stockQuantity: 5m,
            failOnDeliverySave: true);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DispatchAsync(
                app.Delivery.Id));

        // The Inventory save happened before the failure. The shared
        // transaction must roll that deduction back.
        Assert.Equal(5m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(5m, await app.ReadLocationBalanceAsync());
        Assert.Empty(await app.ReadStockOutTransactionsAsync());

        // The delivery must not be marked dispatched either.
        Assert.Equal(
            DeliveryStatus.ReadyForDispatch,
            await app.ReadDeliveryStatusAsync());
    }

    [Fact]
    public async Task DispatchAsync_InsufficientStock_LeavesBothSidesUnchanged()
    {
        // Arrange
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await DispatchTestApp.CreateAsync(
            connectionString,
            quantityPrepared: 6m,
            stockQuantity: 5m);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DispatchAsync(
                app.Delivery.Id));

        Assert.Equal(5m, await app.ReadAggregateBalanceAsync());
        Assert.Empty(await app.ReadStockOutTransactionsAsync());
        Assert.Equal(
            DeliveryStatus.ReadyForDispatch,
            await app.ReadDeliveryStatusAsync());
    }

    [Fact]
    public async Task DispatchAsync_SecondRequest_DoesNotDeductStockTwice()
    {
        // Arrange
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await DispatchTestApp.CreateAsync(
            connectionString,
            quantityPrepared: 3m,
            stockQuantity: 5m);

        await app.Service.DispatchAsync(
            app.Delivery.Id);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DispatchAsync(
                app.Delivery.Id));

        Assert.Equal(2m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(2m, await app.ReadLocationBalanceAsync());

        var stockOutTransactions = await app.ReadStockOutTransactionsAsync();

        Assert.Single(stockOutTransactions);
        Assert.Equal(3m, stockOutTransactions[0].Quantity);
    }

    [Fact]
    public async Task DispatchAsync_TwoSimultaneousRequests_OnlyOneDeductsStock()
    {
        // Arrange
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await DispatchTestApp.CreateAsync(
            connectionString,
            quantityPrepared: 3m,
            stockQuantity: 5m);

        await using var first = app.CreateDispatcher();
        await using var second = app.CreateDispatcher();

        // Both requests wait on the same gate, then run together. They are
        // not called one after the other.
        var gate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var firstAttempt = Task.Run(async () =>
        {
            await gate.Task;
            return await AttemptAsync(first.Service, app);
        });

        var secondAttempt = Task.Run(async () =>
        {
            await gate.Task;
            return await AttemptAsync(second.Service, app);
        });

        gate.SetResult();

        // Act
        var results = await Task.WhenAll(firstAttempt, secondAttempt);

        // Assert: exactly one request dispatched the delivery.
        var failures = results.Where(result => !result.Success).ToArray();

        Assert.Single(results, result => result.Success);
        Assert.Single(failures);
        Assert.IsType<InvalidOperationException>(failures[0].Error);
        Assert.Contains(
            "ready for dispatch",
            failures[0].Error!.Message);

        // Stock is deducted exactly once, for the whole batch.
        Assert.Equal(2m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(2m, await app.ReadLocationBalanceAsync());

        var stockOutTransactions = await app.ReadStockOutTransactionsAsync();

        Assert.Single(stockOutTransactions);
        Assert.Equal(3m, stockOutTransactions[0].Quantity);

        Assert.Equal(
            DeliveryStatus.Dispatched,
            await app.ReadDeliveryStatusAsync());
    }

    [Fact]
    public async Task DispatchAsync_RowLockedByAnotherTransaction_WaitsForIt()
    {
        // Arrange
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await DispatchTestApp.CreateAsync(
            connectionString,
            quantityPrepared: 3m,
            stockQuantity: 5m);

        await using var dispatcher = app.CreateDispatcher();
        await using var blockingDb = app.CreateDeliveryContext();
        await using var blockingTransaction =
            await blockingDb.Database.BeginTransactionAsync();

        // Hold the same row lock the dispatch takes. A dispatch that does not
        // use the lock would finish while this transaction is still open.
        await blockingDb.Database.ExecuteSqlRawAsync(
            "SELECT * FROM [Deliveries] WITH (UPDLOCK, HOLDLOCK) " +
            "WHERE [Id] = {0}",
            app.Delivery.Id);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        // Act
        var dispatchTask = dispatcher.Service.DispatchAsync(
            app.Delivery.Id);

        await Task.Delay(1000);

        Assert.False(
            dispatchTask.IsCompleted,
            "The dispatch did not wait for the delivery row lock.");

        await blockingTransaction.RollbackAsync();

        var response = await dispatchTask;
        stopwatch.Stop();

        // Assert
        Assert.True(
            stopwatch.Elapsed >= TimeSpan.FromMilliseconds(900),
            "The dispatch did not wait for the delivery row lock.");
        Assert.Equal(DeliveryStatus.Dispatched, response.Status);
        Assert.Equal(2m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(2m, await app.ReadLocationBalanceAsync());
    }

    [Fact]
    public async Task DispatchAsync_FirstAttemptFails_RollsBackAndLaterRetrySucceeds()
    {
        // Arrange
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await DispatchTestApp.CreateAsync(
            connectionString,
            quantityPrepared: 3m,
            stockQuantity: 5m);

        // Act: the first attempt fails while saving the delivery status.
        await using (var failing = app.CreateDispatcher(
                         failOnDeliverySave: true))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => failing.Service.DispatchAsync(
                    app.Delivery.Id));
        }

        // Assert: the failed attempt left no trace and released the lock.
        Assert.Equal(5m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(5m, await app.ReadLocationBalanceAsync());
        Assert.Empty(await app.ReadStockOutTransactionsAsync());
        Assert.Equal(
            DeliveryStatus.ReadyForDispatch,
            await app.ReadDeliveryStatusAsync());

        // Act: a later valid retry succeeds.
        await using var retry = app.CreateDispatcher();

        var response = await retry.Service.DispatchAsync(
            app.Delivery.Id);

        // Assert
        Assert.Equal(DeliveryStatus.Dispatched, response.Status);
        Assert.Equal(2m, await app.ReadAggregateBalanceAsync());
        Assert.Equal(2m, await app.ReadLocationBalanceAsync());

        var stockOutTransactions = await app.ReadStockOutTransactionsAsync();

        Assert.Single(stockOutTransactions);
        Assert.Equal(3m, stockOutTransactions[0].Quantity);
        Assert.Equal(
            DeliveryStatus.Dispatched,
            await app.ReadDeliveryStatusAsync());
    }

    private static async Task<DispatchAttempt> AttemptAsync(
        DeliveryService service,
        DispatchTestApp app)
    {
        try
        {
            var response = await service.DispatchAsync(
                app.Delivery.Id);

            return new DispatchAttempt(true, response, null);
        }
        catch (Exception exception)
            when (exception is InvalidOperationException
                  or KeyNotFoundException)
        {
            return new DispatchAttempt(false, null, exception);
        }
    }

    private sealed record DispatchAttempt(
        bool Success,
        DeliveryResponse? Response,
        Exception? Error);

    [Fact]
    public async Task IssuanceLinkedDelivery_ConcurrentAllocationAndDispatch_AreSerialized()
    {
        if (!TryGetConnectionString(out var connectionString))
            return;

        await using var app = await DispatchTestApp.CreateAsync(connectionString,
            quantityPrepared: 3m, stockQuantity: 5m);
        var original = app.Delivery.Items.Single();
        var requisitionId = Guid.NewGuid();
        var issuance = new DeliveryIssuanceSource(Guid.NewGuid(), "ISS-SQL-001", requisitionId, "Issued",
            [new DeliveryIssuanceLineSource(original.InventoryItemId, original.StorageLocationId, 5m)]);
        var requisition = new IssuedRequisitionLookup(issuance);
        var issuanceLookup = new FakeDeliveryIssuanceLookup { Issuance = issuance };

        CreateDeliveryRequest Request() => new()
        {
            RequisitionId = requisitionId,
            IssuanceId = issuance.IssuanceId,
            RequestId = Guid.NewGuid(),
            Items = [new CreateDeliveryItemRequest
            {
                InventoryItemId = original.InventoryItemId,
                StorageLocationId = original.StorageLocationId,
                QuantityPrepared = 3m
            }]
        };

        static async Task<DeliveryResponse?> TryOperationAsync(Func<Task<DeliveryResponse>> operation)
        {
            try { return await operation(); }
            catch (InvalidOperationException) { return null; }
        }

        await using var first = app.CreateDispatcher(requisitionLookup: requisition, issuanceLookup: issuanceLookup);
        await using var second = app.CreateDispatcher(requisitionLookup: requisition, issuanceLookup: issuanceLookup);
        var allocations = await Task.WhenAll(
            TryOperationAsync(() => first.Service.CreateAsync(Request())),
            TryOperationAsync(() => second.Service.CreateAsync(Request())));
        var successful = Assert.Single(allocations.OfType<DeliveryResponse>());
        var ready = await first.Service.MarkReadyForDispatchAsync(successful.Id);
        Assert.Equal(DeliveryStatus.ReadyForDispatch, ready.Status);

        var dispatches = await Task.WhenAll(
            TryOperationAsync(() => first.Service.DispatchAsync(successful.Id)),
            TryOperationAsync(() => second.Service.DispatchAsync(successful.Id)));
        Assert.Equal(DeliveryStatus.Dispatched, Assert.Single(dispatches.OfType<DeliveryResponse>()).Status);
        Assert.Equal(5m, await app.ReadLocationBalanceAsync());
        Assert.Empty(await app.ReadStockOutTransactionsAsync());
    }

    private sealed class IssuedRequisitionLookup(DeliveryIssuanceSource issuance) : IRequisitionDeliveryLookup
    {
        public Task<RequisitionDeliverySource?> GetRequisitionAsync(
            Guid requisitionId, CancellationToken cancellationToken = default) =>
            Task.FromResult<RequisitionDeliverySource?>(new RequisitionDeliverySource(
                requisitionId, "RIS-SQL-001", "Fulfilled", Guid.NewGuid(), issuance.Lines.Select(line =>
                    new RequisitionDeliveryItemSource(line.InventoryItemId, line.QuantityIssued)).ToArray()));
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
                $"The integration tests only run against a database whose " +
                $"name starts with '{TestDatabasePrefix}'. " +
                $"'{databaseName}' is refused.");
        }

        return true;
    }

    private sealed class DispatchTestApp : IAsyncDisposable
    {
        private static readonly Guid ProcessingDepartmentId =
            Guid.Parse("00000000-0000-0000-0000-0000000000A1");

        private readonly string _connectionString;
        private readonly Guid _inventoryItemId;
        private readonly Guid _locationId;

        private DispatchTestApp(
            string connectionString,
            DeliveryDbContext deliveryDb,
            InventoryDbContext inventoryDb,
            DeliveryService service,
            DeliveryEntity delivery,
            Guid inventoryItemId,
            Guid locationId)
        {
            _connectionString = connectionString;
            DeliveryDb = deliveryDb;
            InventoryDb = inventoryDb;
            Service = service;
            Delivery = delivery;
            _inventoryItemId = inventoryItemId;
            _locationId = locationId;
        }

        public DeliveryDbContext DeliveryDb { get; }

        public InventoryDbContext InventoryDb { get; }

        public DeliveryService Service { get; }

        public DeliveryEntity Delivery { get; }


        public static async Task<DispatchTestApp> CreateAsync(
            string connectionString,
            decimal quantityPrepared,
            decimal stockQuantity,
            bool failOnDeliverySave = false)
        {
            var deliveryOptions =
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseSqlServer(connectionString)
                    .Options;

            var inventoryOptions =
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseSqlServer(connectionString)
                    .Options;

            var deliveryDb = new DeliveryDbContext(deliveryOptions);
            var inventoryDb = new InventoryDbContext(inventoryOptions);

            // Create the schema for both modules on the dedicated test
            // database the guard above validated. No migration is applied and
            // no existing table is dropped or changed.
            if (!await deliveryDb.Database.CanConnectAsync())
                await deliveryDb.Database.EnsureCreatedAsync();

            await EnsureModuleTablesAsync(
                deliveryDb,
                "Deliveries",
                deliveryDb.Database);

            await EnsureModuleTablesAsync(
                inventoryDb,
                "InventoryItems",
                inventoryDb.Database);

            var inventoryRepository = new InventoryRepository(inventoryDb);
            var inventoryService = new InventoryService(
                inventoryRepository,
                new FakeItemUsageLookup(),
                InventoryAccessTestData.Provider());

            var suffix = Guid.NewGuid().ToString("N")[..8];

            var warehouse = await inventoryService.CreateWarehouseAsync(
                new CreateWarehouseRequest($"WH-{suffix}", "Test Warehouse"));

            var category = new InventoryCategory($"CAT-{suffix}", "Category");
            var unit = new UnitOfMeasure($"PCS-{suffix}", "Pieces");

            inventoryDb.InventoryCategories.Add(category);
            inventoryDb.UnitsOfMeasure.Add(unit);
            await inventoryDb.SaveChangesAsync();

            var item = await inventoryService.CreateItemAsync(
                new CreateInventoryItemRequest(
                    $"ITEM-{suffix}",
                    "Test Item",
                    category.Id,
                    unit.Id,
                    null,
                    0m));

            var location = await inventoryService.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id,
                    $"LOC-{suffix}",
                    "Test Location"));

            await inventoryService.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    item.Id,
                    location.Id,
                    stockQuantity,
                    $"OPEN-{suffix}"));

            var delivery = new DeliveryEntity(
                $"DEL-{suffix}",
                Guid.NewGuid(),
                Guid.NewGuid());

            delivery.AddItem(new DeliveryItemEntity(
                item.Id,
                location.Id,
                quantityPrepared));

            delivery.MarkReadyForDispatch();

            var deliveryRepository = new DeliveryRepository(deliveryDb);
            await deliveryRepository.AddAsync(delivery);
            await deliveryRepository.SaveChangesAsync();

            IDeliveryRepository repository = failOnDeliverySave
                ? new FailingSaveDeliveryRepository(deliveryRepository)
                : deliveryRepository;

            var service = new DeliveryService(
                repository,
                inventoryService,
                new ThrowingRequisitionLookup(),
                new DeliveryDispatchUnitOfWork(deliveryDb, inventoryDb),
                new FakeAccessContextProvider(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    ProcessingDepartmentId,
                    ["deliveries.read", "deliveries.create", "deliveries.update", "deliveries.dispatch"]),
                new FakeDeliveryIssuanceLookup(),
                new FakeDeliveryProcessingDepartmentDirectory(
                    ProcessingDepartmentId));

            return new DispatchTestApp(
                connectionString,
                deliveryDb,
                inventoryDb,
                service,
                delivery,
                item.Id,
                location.Id);
        }

        public Dispatcher CreateDispatcher(
            bool failOnDeliverySave = false,
            IRequisitionDeliveryLookup? requisitionLookup = null,
            FakeDeliveryIssuanceLookup? issuanceLookup = null)
        {
            var deliveryDb = new DeliveryDbContext(
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);

            var inventoryDb = new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);

            IDeliveryRepository repository = failOnDeliverySave
                ? new FailingSaveDeliveryRepository(new DeliveryRepository(deliveryDb))
                : (IDeliveryRepository)new DeliveryRepository(deliveryDb);

            var inventoryRepository = new InventoryRepository(inventoryDb);
            var inventoryService = new InventoryService(
                inventoryRepository,
                new FakeItemUsageLookup(),
                InventoryAccessTestData.Provider());

            var service = new DeliveryService(
                repository,
                inventoryService,
                requisitionLookup ?? new ThrowingRequisitionLookup(),
                new DeliveryDispatchUnitOfWork(deliveryDb, inventoryDb),
                new FakeAccessContextProvider(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    ProcessingDepartmentId,
                    ["deliveries.read", "deliveries.create", "deliveries.update", "deliveries.dispatch"]),
                issuanceLookup ?? new FakeDeliveryIssuanceLookup(),
                new FakeDeliveryProcessingDepartmentDirectory(
                    ProcessingDepartmentId));

            return new Dispatcher(service, deliveryDb, inventoryDb);
        }

        public DeliveryDbContext CreateDeliveryContext()
        {
            return new DeliveryDbContext(
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);
        }

        public sealed class Dispatcher : IAsyncDisposable
        {
            public DeliveryService Service { get; }

            private readonly DeliveryDbContext _deliveryDb;
            private readonly InventoryDbContext _inventoryDb;

            public Dispatcher(
                DeliveryService service,
                DeliveryDbContext deliveryDb,
                InventoryDbContext inventoryDb)
            {
                Service = service;
                _deliveryDb = deliveryDb;
                _inventoryDb = inventoryDb;
            }

            public async ValueTask DisposeAsync()
            {
                await _deliveryDb.DisposeAsync();
                await _inventoryDb.DisposeAsync();
            }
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

            // EnsureCreated on a second context cannot add tables to a database
            // that already contains tables, so the module schema is created
            // from its own model script. The script batches are separated by
            // GO lines, which SQL Server clients must split themselves.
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

        public async Task<decimal> ReadAggregateBalanceAsync()
        {
            await using var db = CreateInventoryContext();

            return await db.InventoryStockBalances
                .AsNoTracking()
                .Where(x => x.InventoryItemId == _inventoryItemId)
                .Select(x => x.QuantityOnHand)
                .SingleAsync();
        }

        public async Task<decimal> ReadLocationBalanceAsync()
        {
            await using var db = CreateInventoryContext();

            return await db.InventoryLocationStockBalances
                .AsNoTracking()
                .Where(x =>
                    x.InventoryItemId == _inventoryItemId &&
                    x.StorageLocationId == _locationId)
                .Select(x => x.QuantityOnHand)
                .SingleAsync();
        }

        public async Task<IReadOnlyList<InventoryStockTransaction>>
            ReadStockOutTransactionsAsync()
        {
            await using var db = CreateInventoryContext();

            return await db.InventoryStockTransactions
                .AsNoTracking()
                .Where(x =>
                    x.InventoryItemId == _inventoryItemId &&
                    x.TransactionType ==
                        InventoryStockTransactionType.StockOut)
                .ToListAsync();
        }

        public async Task<DeliveryStatus> ReadDeliveryStatusAsync()
        {
            await using var db = new DeliveryDbContext(
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);

            return await db.Deliveries
                .AsNoTracking()
                .Where(x => x.Id == Delivery.Id)
                .Select(x => x.Status)
                .SingleAsync();
        }

        private InventoryDbContext CreateInventoryContext()
        {
            return new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseSqlServer(_connectionString)
                    .Options);
        }

        public async ValueTask DisposeAsync()
        {
            await DeliveryDb.DisposeAsync();
            await InventoryDb.DisposeAsync();
        }
    }

    /// <summary>
    /// Delegates reads to the real repository but fails the Delivery save.
    /// This simulates a persistence failure after the Inventory deduction has
    /// already run inside the shared transaction.
    /// </summary>
    private sealed class FailingSaveDeliveryRepository : IDeliveryRepository
    {
        private readonly IDeliveryRepository _inner;

        public FailingSaveDeliveryRepository(IDeliveryRepository inner)
        {
            _inner = inner;
        }

        public Task AddAsync(
            DeliveryEntity delivery,
            CancellationToken cancellationToken = default) =>
            _inner.AddAsync(delivery, cancellationToken);

        public Task<DeliveryEntity?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            _inner.GetByIdAsync(id, cancellationToken);

        public Task<DeliveryEntity?> GetByIdForDispatchAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            _inner.GetByIdForDispatchAsync(id, cancellationToken);

        public Task<IReadOnlyList<DeliveryEntity>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            _inner.GetAllAsync(cancellationToken);

        public Task LockRequisitionAllocationsAsync(Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            _inner.LockRequisitionAllocationsAsync(requisitionId, cancellationToken);

        public Task<IReadOnlyList<DeliveryEntity>> GetByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            _inner.GetByRequisitionIdAsync(requisitionId, cancellationToken);

        public Task<IReadOnlyList<DeliveryEntity>> GetSummariesAsync(
            IReadOnlyCollection<Guid>? requisitionIds,
            CancellationToken cancellationToken = default) =>
            _inner.GetSummariesAsync(requisitionIds, cancellationToken);

        public Task<bool> DeliveryNumberExistsAsync(
            string deliveryNumber,
            CancellationToken cancellationToken = default) =>
            _inner.DeliveryNumberExistsAsync(deliveryNumber, cancellationToken);

        public Task<bool> IsInventoryItemReferencedAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default) =>
            _inner.IsInventoryItemReferencedAsync(
                inventoryItemId,
                cancellationToken);

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException(
                "Simulated failure while persisting the delivery status.");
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
