
using BuildingBlocks.Application.Security;
using Inventory.Application.Contracts;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Domain.Entities;

namespace Inventory.Application.Services;

public sealed class InventoryService : IInventoryService
{
    private const int MaxPageSize = 100;

    private readonly IInventoryRepository _repository;
    private readonly IInventoryItemUsageLookup _itemUsageLookup;
    private readonly IAccessContextProvider _accessContextProvider;
    private readonly IInventoryNotificationSink? _notificationSink;

    public InventoryService(
        IInventoryRepository repository,
        IInventoryItemUsageLookup itemUsageLookup,
        IAccessContextProvider accessContextProvider,
        IInventoryNotificationSink? notificationSink = null)
    {
        _repository = repository;
        _itemUsageLookup = itemUsageLookup;
        _accessContextProvider = accessContextProvider;
        _notificationSink = notificationSink;
    }

    /// <summary>
    /// Fails closed when the request has no access context.
    /// </summary>
    /// <remarks>
    /// Inventory records are shared operational data, so access never depends
    /// on the caller's department and this method does not read
    /// <see cref="AccessContext.DepartmentId"/>. Functional permissions are
    /// enforced by the API permission policies. This check only makes sure a
    /// protected Inventory operation can never run without an authenticated
    /// access context, even when a caller reaches the service without a
    /// controller policy.
    /// </remarks>
    private async Task<AccessContext> EnsureAccessContextAsync(
        CancellationToken cancellationToken = default)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (access is null)
        {
            throw new UnauthorizedAccessException(
                "Inventory operations require an authenticated access context.");
        }

        return access;
    }

    public async Task<InventoryCategory> CreateCategoryAsync(
        CreateInventoryCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        var code = request.Code?.Trim().ToUpperInvariant()
            ?? string.Empty;

        if (await _repository.CategoryCodeExistsAsync(
                code, cancellationToken))
        {
            throw new InvalidOperationException(
                $"Category code '{code}' already exists.");
        }

        var category = new InventoryCategory(
            code,
            request.Name,
            request.Description);

        await _repository.AddCategoryAsync(
            category, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return category;
    }

        public async Task<IReadOnlyCollection<InventoryCategory>>
        GetCategoriesAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        return await _repository.GetCategoriesAsync(cancellationToken);
    }

    public async Task<InventoryCategory?> GetCategoryByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
            throw new ArgumentException(
                "Category ID is required.",
                nameof(id));

        return await _repository.GetCategoryByIdAsync(
            id, cancellationToken);
    }

    public async Task<InventoryCategory?> UpdateCategoryAsync(
        Guid id,
        UpdateInventoryCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (id == Guid.Empty)
            throw new ArgumentException(
                "Category ID is required.",
                nameof(id));

        var category = await _repository.GetCategoryByIdAsync(
            id, cancellationToken);

        if (category is null)
            return null;

        category.Update(
            request.Name,
            request.Description);

        await _repository.SaveChangesAsync(cancellationToken);

        return category;
    }

    public async Task<bool> DeleteCategoryAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
            throw new ArgumentException(
                "Category ID is required.",
                nameof(id));

        var category = await _repository.GetCategoryByIdAsync(
            id, cancellationToken);

        if (category is null)
            return false;

        if (await _repository.IsCategoryReferencedByItemsAsync(
                id, cancellationToken))
        {
            throw new InvalidOperationException(
                "Cannot delete category because it is referenced " +
                "by one or more inventory items. Remove or reassign those " +
                "items first.");
        }

        await _repository.DeleteCategoryAsync(
            category, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<UnitOfMeasure> CreateUnitOfMeasureAsync(
        CreateUnitOfMeasureRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        var code = request.Code?.Trim().ToUpperInvariant()
            ?? string.Empty;

        if (await _repository.UnitCodeExistsAsync(
                code, cancellationToken))
        {
            throw new InvalidOperationException(
                $"Unit of measure code '{code}' already exists.");
        }

        var unit = new UnitOfMeasure(
            code,
            request.Name);

        await _repository.AddUnitOfMeasureAsync(
            unit, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return unit;
    }

        public async Task<IReadOnlyCollection<UnitOfMeasure>>
        GetUnitsOfMeasureAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        return await _repository.GetUnitsOfMeasureAsync(cancellationToken);
    }

    public async Task<UnitOfMeasure?> GetUnitOfMeasureByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
            throw new ArgumentException(
                "Unit of measure ID is required.",
                nameof(id));

        return await _repository.GetUnitOfMeasureByIdAsync(
            id, cancellationToken);
    }

    public async Task<UnitOfMeasure?> UpdateUnitOfMeasureAsync(
        Guid id,
        UpdateUnitOfMeasureRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (id == Guid.Empty)
            throw new ArgumentException(
                "Unit of measure ID is required.",
                nameof(id));

        var unit = await _repository.GetUnitOfMeasureByIdAsync(
            id, cancellationToken);

        if (unit is null)
            return null;

        var name = request.Name?.Trim() ?? string.Empty;

        unit.Update(name);

        await _repository.SaveChangesAsync(cancellationToken);

        return unit;
    }

    public async Task<bool> DeleteUnitOfMeasureAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
            throw new ArgumentException(
                "Unit of measure ID is required.",
                nameof(id));

        var unit = await _repository.GetUnitOfMeasureByIdAsync(
            id, cancellationToken);

        if (unit is null)
            return false;

        if (await _repository.IsUnitOfMeasureReferencedByItemsAsync(
                id, cancellationToken))
        {
            throw new InvalidOperationException(
                "Cannot delete unit of measure because it is referenced " +
                "by one or more inventory items. Remove or reassign those " +
                "items first.");
        }

        await _repository.DeleteUnitOfMeasureAsync(
            unit, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<InventoryItem> CreateItemAsync(
        CreateInventoryItemRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (request.CategoryId == Guid.Empty)
        {
            throw new ArgumentException(
                "Category is required.",
                nameof(request.CategoryId));
        }

        if (request.UnitOfMeasureId == Guid.Empty)
        {
            throw new ArgumentException(
                "Unit of measure is required.",
                nameof(request.UnitOfMeasureId));
        }

        var code = request.ItemCode?.Trim().ToUpperInvariant()
            ?? string.Empty;

        if (await _repository.ItemCodeExistsAsync(
                code, cancellationToken))
        {
            throw new InvalidOperationException(
                $"Inventory item code '{code}' already exists.");
        }

        var category = await _repository.GetCategoryByIdAsync(
            request.CategoryId, cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException(
                $"Category '{request.CategoryId}' was not found.");
        }

        if (!category.IsActive)
        {
            throw new InvalidOperationException(
                "Cannot create an item in an inactive category.");
        }

        var unit = await _repository.GetUnitOfMeasureByIdAsync(
            request.UnitOfMeasureId, cancellationToken);

        if (unit is null)
        {
            throw new KeyNotFoundException(
                $"Unit of measure '{request.UnitOfMeasureId}' was not found.");
        }

        if (!unit.IsActive)
        {
            throw new InvalidOperationException(
                "Cannot create an item with an inactive unit of measure.");
        }

        var stockNumber = await _repository.GetNextStockNumberAsync(
            cancellationToken);

        var item = new InventoryItem(
            code,
            stockNumber,
            request.Name,
            request.CategoryId,
            request.UnitOfMeasureId,
            request.Description,
            request.ReorderLevel);

        await _repository.AddItemAsync(item, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return item;
    }

    public async Task<IReadOnlyCollection<InventoryItem>> GetItemsAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        return await _repository.GetItemsAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryItem>> GetItemsByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(ids);

        return await _repository.GetItemsByIdsAsync(ids, cancellationToken);
    }

    public async Task<InventoryItem?> GetItemByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory item ID is required.",
                nameof(id));
        }

        return await _repository.GetItemByIdAsync(id, cancellationToken);
    }

    public async Task<InventoryStockBalance?> GetStockBalanceAsync(
    Guid inventoryItemId,
    CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        return await _repository.GetStockBalanceByItemIdAsync(
            inventoryItemId,
            cancellationToken);
    }

    public async Task<InventoryStockBalance?> GetStockBalanceOrEmptyAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        var balance = await _repository.GetStockBalanceByItemIdAsync(
            inventoryItemId,
            cancellationToken);

        if (balance is not null)
            return balance;

        var item = await _repository.GetItemByIdAsync(
            inventoryItemId,
            cancellationToken);

        // An existing item without a balance row has never received stock.
        return item is null
            ? null
            : new InventoryStockBalance(inventoryItemId);
    }

    public async Task<IReadOnlyCollection<InventoryStockBalanceSummaryResponse>>
        GetStockBalanceSummariesAsync(
            Guid? inventoryItemId,
                    string? status,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (inventoryItemId == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory item ID is required.",
                nameof(inventoryItemId));
        }

        var normalizedStatus = NormalizeStockStatus(status);

        if (inventoryItemId.HasValue)
        {
            var item = await _repository.GetItemByIdAsync(
                inventoryItemId.Value,
                cancellationToken);

            if (item is null)
            {
                throw new KeyNotFoundException(
                    $"Inventory item '{inventoryItemId}' was not found.");
            }
        }

        var summaries = await _repository.GetStockBalanceSummariesAsync(
            inventoryItemId,
            cancellationToken);

        if (normalizedStatus is null)
            return summaries;

        return summaries
            .Where(summary => string.Equals(
                summary.Status,
                normalizedStatus,
                StringComparison.Ordinal))
            .ToArray();
    }

    public async Task<InventoryStockBalanceSummaryResponse> GetStockByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(barcode))
        {
            throw new ArgumentException(
                "Barcode is required.",
                nameof(barcode));
        }

        var normalizedBarcode = barcode.Trim();

        if (normalizedBarcode.Length != 6 ||
            !normalizedBarcode.All(char.IsAsciiDigit))
        {
            throw new ArgumentException(
                "Barcode must be the six-digit stock number.",
                nameof(barcode));
        }

        var item = await _repository.GetItemByStockNumberAsync(
            normalizedBarcode,
            cancellationToken);

        if (item is null)
        {
            throw new KeyNotFoundException(
                $"No inventory stock was found for barcode " +
                $"'{normalizedBarcode}'.");
        }

        var summaries = await _repository.GetStockBalanceSummariesAsync(
            item.Id,
            cancellationToken);

        return summaries.Single();
    }

    public async Task<InventoryStockCardResponse> GetStockCardAsync(
        Guid? inventoryItemId,
        string? stockNumber,
        DateTime? startDate = null,
        DateTime? endDate = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ValidateStockCardRequest(
            inventoryItemId,
            stockNumber,
            startDate,
            endDate,
            page,
            pageSize);

        var item = await ResolveStockCardItemAsync(
            inventoryItemId,
            stockNumber,
            cancellationToken);

        var unit = await _repository.GetUnitOfMeasureByIdAsync(
            item.UnitOfMeasureId,
            cancellationToken);

        var itemResponse = new InventoryStockCardItemResponse(
            item.StockNumber,
            item.ItemCode,
            item.Name,
            item.Description,
            unit?.Name,
            item.ReorderLevel);

        var transactions =
            await _repository.GetStockTransactionsByItemIdOrderedAsync(
                item.Id,
                cancellationToken);

        // Walk every transaction of the item in chronological order so the
        // running balance is correct even when date filtering excludes
        // earlier or later transactions.
        var movements = new List<InventoryStockCardMovementResponse>();
        decimal runningBalance = 0m;

        var transferReferences = GetInternalTransferReferenceNumbers(
            transactions);

        var emittedTransferReferences = new HashSet<string>();

        foreach (var transaction in transactions)
        {
            if (transaction.ReferenceNumber is not null &&
                transferReferences.Contains(transaction.ReferenceNumber))
            {
                // Internal transfers net to zero on the item total, so
                // they are shown as a single transfer movement and do
                // not change the running balance.
                if (emittedTransferReferences.Add(transaction.ReferenceNumber))
                {
                    if (IsTransactionInRange(transaction, startDate, endDate))
                    {
                        movements.Add(
                            CreateTransferMovement(
                                transaction,
                                runningBalance));
                    }
                }

                continue;
            }

            runningBalance += GetSignedDelta(transaction);

            if (!IsTransactionInRange(transaction, startDate, endDate))
            {
                continue;
            }

            movements.Add(
                CreateStockCardMovement(transaction, runningBalance));
        }

        var totalCount = movements.Count;
        var skip = (page - 1) * pageSize;

        return new InventoryStockCardResponse(
            itemResponse,
            page,
            pageSize,
            totalCount,
            movements
                .Skip(skip)
                .Take(pageSize)
                .ToArray());
    }

    private static void ValidateStockCardRequest(
        Guid? inventoryItemId,
        string? stockNumber,
        DateTime? startDate,
        DateTime? endDate,
        int page,
        int pageSize)
    {
        if (inventoryItemId.HasValue && stockNumber is not null)
        {
            throw new ArgumentException(
                "Provide either 'stockNumber' or 'inventoryItemId', not both.");
        }

        if (!inventoryItemId.HasValue && string.IsNullOrWhiteSpace(stockNumber))
        {
            throw new ArgumentException(
                "An inventory item identifier is required. " +
                "Provide either 'stockNumber' or 'inventoryItemId'.");
        }

        if (page < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(page),
                "Page must be at least 1.");
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                $"Page size must be between 1 and {MaxPageSize}.");
        }

        if (startDate.HasValue &&
            endDate.HasValue &&
            startDate.Value.Date > endDate.Value.Date)
        {
            throw new ArgumentException(
                "startDate must be less than or equal to endDate.");
        }
    }

    private async Task<InventoryItem> ResolveStockCardItemAsync(
        Guid? inventoryItemId,
        string? stockNumber,
        CancellationToken cancellationToken)
    {
        if (inventoryItemId.HasValue)
        {
            var item = await _repository.GetItemByIdAsync(
                inventoryItemId.Value,
                cancellationToken);

            if (item is null)
            {
                throw new KeyNotFoundException(
                    $"Inventory item '{inventoryItemId}' was not found.");
            }

            return item;
        }

        var normalizedStockNumber = stockNumber!.Trim();

        var itemByStockNumber = await _repository.GetItemByStockNumberAsync(
            normalizedStockNumber,
            cancellationToken);

        if (itemByStockNumber is null)
        {
            throw new KeyNotFoundException(
                $"Inventory item with stock number " +
                $"'{normalizedStockNumber}' was not found.");
        }

        return itemByStockNumber;
    }

    private static decimal GetSignedDelta(InventoryStockTransaction transaction)
    {
        return transaction.TransactionType switch
        {
            InventoryStockTransactionType.StockIn => transaction.Quantity,
            InventoryStockTransactionType.StockOut => -transaction.Quantity,
            InventoryStockTransactionType.Adjustment =>
                transaction.QuantityAfter - transaction.QuantityBefore,
            _ => throw new ArgumentOutOfRangeException(
                nameof(transaction),
                $"Unsupported transaction type '{transaction.TransactionType}'.")
        };
    }

    private static InventoryStockCardMovementResponse CreateStockCardMovement(
        InventoryStockTransaction transaction,
        decimal runningBalance)
    {
        var receiptQuantity =
            transaction.TransactionType == InventoryStockTransactionType.StockIn
                ? transaction.Quantity
                : 0m;

        var issuanceQuantity =
            transaction.TransactionType == InventoryStockTransactionType.StockOut
                ? transaction.Quantity
                : 0m;

        var adjustmentQuantity =
            transaction.TransactionType == InventoryStockTransactionType.Adjustment
                ? transaction.QuantityAfter - transaction.QuantityBefore
                : 0m;

        return new InventoryStockCardMovementResponse(
            transaction.CreatedAtUtc,
            transaction.ReferenceNumber,
            transaction.TransactionType.ToString(),
            null,
            receiptQuantity,
            issuanceQuantity,
            adjustmentQuantity,
            runningBalance,
            transaction.Remarks);
    }

    private static InventoryStockCardMovementResponse CreateTransferMovement(
        InventoryStockTransaction transaction,
        decimal runningBalance)
    {
        return new InventoryStockCardMovementResponse(
            transaction.CreatedAtUtc,
            transaction.ReferenceNumber,
            "Transfer",
            null,
            0m,
            0m,
            0m,
            runningBalance,
            null);
    }

    private static bool IsTransactionInRange(
        InventoryStockTransaction transaction,
        DateTime? startDate,
        DateTime? endDate)
    {
        var transactionDate = transaction.CreatedAtUtc.Date;

        return (!startDate.HasValue ||
                transactionDate >= startDate.Value.Date) &&
            (endDate is null ||
                transactionDate <= endDate.Value.Date);
    }

    private static HashSet<string> GetInternalTransferReferenceNumbers(
        IReadOnlyCollection<InventoryStockTransaction> transactions)
    {
        var byReference = new Dictionary<string, List<InventoryStockTransaction>>();

        foreach (var transaction in transactions)
        {
            if (transaction.ReferenceNumber is null)
            {
                continue;
            }

            if (!byReference.TryGetValue(
                    transaction.ReferenceNumber,
                    out var group))
            {
                group = new List<InventoryStockTransaction>();
                byReference.Add(transaction.ReferenceNumber, group);
            }

            group.Add(transaction);
        }

        var transferReferences = new HashSet<string>();

        foreach (var group in byReference.Values)
        {
            var hasStockOut = group.Any(transaction =>
                transaction.TransactionType ==
                InventoryStockTransactionType.StockOut);

            var hasStockIn = group.Any(transaction =>
                transaction.TransactionType ==
                InventoryStockTransactionType.StockIn);

            if (!hasStockOut || !hasStockIn)
            {
                continue;
            }

            // Internal transfers are bound to source and destination
            // storage locations, so every transaction must have a
            // storage location and the locations must differ.
            if (group.Any(transaction =>
                    transaction.StorageLocationId is null))
            {
                continue;
            }

            var distinctLocations = group
                .Select(transaction => transaction.StorageLocationId!.Value)
                .Distinct()
                .Count();

            if (distinctLocations != 2)
            {
                continue;
            }

            transferReferences.Add(group[0].ReferenceNumber!);
        }

        return transferReferences;
    }

    public async Task<IReadOnlyCollection<InventoryStockTransaction>>
    GetStockTransactionsAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        var item = await _repository.GetItemByIdAsync(
            inventoryItemId,
            cancellationToken);

        if (item is null)
        {
            throw new KeyNotFoundException(
                "Inventory item was not found.");
        }

        return await _repository.GetStockTransactionsByItemIdAsync(
            inventoryItemId,
            cancellationToken);
    }

    //warehouse management
    public async Task<Warehouse> CreateWarehouseAsync(
        CreateWarehouseRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        var code = request.Code?.Trim().ToUpperInvariant()
            ?? string.Empty;

        ValidateWarehouseCode(code);
        ValidateWarehouseDetails(request.Name, request.Description);

        if (await _repository.WarehouseCodeExistsAsync(
                code, cancellationToken))
        {
            throw new InvalidOperationException(
                $"Warehouse code '{code}' already exists.");
        }

        var warehouse = new Warehouse(
            code,
            request.Name,
            request.Description);

        await _repository.AddWarehouseAsync(
            warehouse, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return warehouse;
    }

    public async Task<IReadOnlyCollection<Warehouse>> GetWarehousesAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        return await _repository.GetWarehousesAsync(cancellationToken);
    }

    public async Task<Warehouse?> GetWarehouseByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Warehouse ID is required.",
                nameof(id));
        }

        return await _repository.GetWarehouseByIdAsync(
            id, cancellationToken);
    }

    public async Task<Warehouse?> UpdateWarehouseAsync(
        Guid id,
        UpdateWarehouseRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Warehouse ID is required.",
                nameof(id));
        }

        var warehouse = await _repository.GetWarehouseByIdAsync(
            id, cancellationToken);

        if (warehouse is null)
            return null;

        ValidateWarehouseDetails(request.Name, request.Description);

        warehouse.UpdateDetails(
            request.Name,
            request.Description);

        await _repository.SaveChangesAsync(cancellationToken);

        return warehouse;
    }

    public async Task<Warehouse?> SetWarehouseActiveStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Warehouse ID is required.",
                nameof(id));
        }

        var warehouse = await _repository.GetWarehouseByIdAsync(
            id, cancellationToken);

        if (warehouse is null)
            return null;

        if (isActive)
            warehouse.Activate();
        else
            warehouse.Deactivate();

        await _repository.SaveChangesAsync(cancellationToken);

        return warehouse;
    }

    public async Task<bool> DeleteWarehouseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Warehouse ID is required.",
                nameof(id));
        }

        var warehouse = await _repository.GetWarehouseByIdAsync(
            id, cancellationToken);

        if (warehouse is null)
            return false;

        // Storage locations are the link between a warehouse and its
        // inventory stock records, so deleting them would cascade into
        // inventory data. Deactivation is the safe alternative.
        if (await _repository.IsWarehouseReferencedByStorageLocationsAsync(
                id, cancellationToken))
        {
            throw new InvalidOperationException(
                $"Cannot delete warehouse '{warehouse.Code}' because it has " +
                "one or more storage locations. Deactivate the warehouse " +
                "instead to preserve its storage locations and inventory " +
                "records.");
        }

        await _repository.DeleteWarehouseAsync(
            warehouse, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return true;
    }

    //storage location management
    public async Task<StorageLocation> CreateStorageLocationAsync(
        CreateStorageLocationRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (request.WarehouseId == Guid.Empty)
        {
            throw new ArgumentException(
                "Warehouse is required.",
                nameof(request.WarehouseId));
        }

        var code = request.Code?.Trim().ToUpperInvariant()
            ?? string.Empty;

        ValidateStorageLocationCode(code);
        ValidateStorageLocationDetails(
            request.Name,
            request.Description);

        var warehouse = await _repository.GetWarehouseByIdAsync(
            request.WarehouseId,
            cancellationToken);

        if (warehouse is null)
        {
            throw new KeyNotFoundException(
                $"Warehouse '{request.WarehouseId}' was not found.");
        }

        if (!warehouse.IsActive)
        {
            throw new InvalidOperationException(
                "Cannot create a storage location in an inactive warehouse.");
        }

        if (await _repository.StorageLocationCodeExistsAsync(
                request.WarehouseId,
                code,
                cancellationToken))
        {
            throw new InvalidOperationException(
                $"Storage location code '{code}' already exists in this warehouse.");
        }

        var location = new StorageLocation(
            request.WarehouseId,
            code,
            request.Name,
            request.Description);

        await _repository.AddStorageLocationAsync(
            location,
            cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return location;
    }

    public async Task<IReadOnlyCollection<StorageLocation>>
        GetStorageLocationsByWarehouseIdAsync(
            Guid warehouseId,
            CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        var warehouse = await _repository.GetWarehouseByIdAsync(
            warehouseId,
            cancellationToken);

        if (warehouse is null)
        {
            throw new KeyNotFoundException(
                $"Warehouse '{warehouseId}' was not found.");
        }

        return await _repository.GetStorageLocationsByWarehouseIdAsync(
            warehouseId,
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<StorageLocation>>
        GetStorageLocationsAsync(
            Guid? warehouseId,
            CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (warehouseId == Guid.Empty)
        {
            throw new ArgumentException(
                "Warehouse ID is required.",
                nameof(warehouseId));
        }

        if (warehouseId.HasValue)
        {
            var warehouse = await _repository.GetWarehouseByIdAsync(
                warehouseId.Value,
                cancellationToken);

            if (warehouse is null)
            {
                throw new KeyNotFoundException(
                    $"Warehouse '{warehouseId}' was not found.");
            }
        }

        return await _repository.GetStorageLocationsAsync(
            warehouseId,
            cancellationToken);
    }

        public async Task<StorageLocation?> GetStorageLocationByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Storage location ID is required.",
                nameof(id));
        }

        return await _repository.GetStorageLocationByIdAsync(
            id,
            cancellationToken);
    }

    public async Task<StorageLocation?> UpdateStorageLocationAsync(
        Guid id,
        UpdateStorageLocationRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Storage location ID is required.",
                nameof(id));
        }

        var location = await _repository.GetStorageLocationByIdAsync(
            id,
            cancellationToken);

        if (location is null)
            return null;

        ValidateStorageLocationDetails(
            request.Name,
            request.Description);

        location.UpdateDetails(
            request.Name,
            request.Description);

        await _repository.SaveChangesAsync(cancellationToken);

        return location;
    }

    public async Task<StorageLocation?> SetStorageLocationActiveStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Storage location ID is required.",
                nameof(id));
        }

        var location = await _repository.GetStorageLocationByIdAsync(
            id,
            cancellationToken);

        if (location is null)
            return null;

        if (isActive)
        {
            var warehouse = await _repository.GetWarehouseByIdAsync(
                location.WarehouseId,
                cancellationToken);

            if (warehouse is null)
            {
                throw new KeyNotFoundException(
                    $"Warehouse '{location.WarehouseId}' was not found.");
            }

            if (!warehouse.IsActive)
            {
                throw new InvalidOperationException(
                    "Cannot activate a storage location in an inactive " +
                    "warehouse. Activate the warehouse first.");
            }

            location.Activate();
        }
        else
        {
            location.Deactivate();
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return location;
    }

    public async Task<bool> DeleteStorageLocationAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Storage location ID is required.",
                nameof(id));
        }

        var location = await _repository.GetStorageLocationByIdAsync(
            id,
            cancellationToken);

        if (location is null)
            return false;

        if (await _repository.HasLocationStockBalanceAsync(
                id, cancellationToken))
        {
            throw new InvalidOperationException(
                $"Cannot delete storage location '{location.Code}' because " +
                "it has stock balance records. Deactivate the location " +
                "instead to preserve its stock records.");
        }

        if (await _repository.HasStockTransactionsForLocationAsync(
                id, cancellationToken))
        {
            throw new InvalidOperationException(
                $"Cannot delete storage location '{location.Code}' because " +
                "it has inventory transaction history. Deactivate the " +
                "location instead to preserve its transaction history.");
        }

        await _repository.DeleteStorageLocationAsync(
            location, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<InventoryLocationStockBalance?>
        GetLocationStockBalanceAsync(
            Guid inventoryItemId,
            Guid storageLocationId,
            CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (inventoryItemId == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory item ID is required.",
                nameof(inventoryItemId));
        }

        if (storageLocationId == Guid.Empty)
        {
            throw new ArgumentException(
                "Storage location ID is required.",
                nameof(storageLocationId));
        }

        return await _repository.GetLocationStockBalanceAsync(
            inventoryItemId,
            storageLocationId,
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryLocationStockBalance>>
        GetLocationStockBalancesByItemIdAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (inventoryItemId == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory item ID is required.",
                nameof(inventoryItemId));
        }

        return await _repository.GetLocationStockBalancesByItemIdAsync(
            inventoryItemId,
            cancellationToken);
    }

    public async Task<InventoryStockBalanceSummaryResponse> CreateStockAsync(
        CreateStockRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (request.InventoryItemId == Guid.Empty)
            throw new ArgumentException("Inventory item ID is required.");

        if (request.StorageLocationId == Guid.Empty)
            throw new ArgumentException("Storage location ID is required.");

        if (request.QuantityOnHand <= 0)
            throw new ArgumentException(
                "Quantity on hand must be greater than zero.");

        if (request.ReorderLevel < 0)
            throw new ArgumentException(
                "Reorder level cannot be negative.");

        var item = await _repository.GetItemByIdAsync(
            request.InventoryItemId,
            cancellationToken);

        if (item is null)
            throw new KeyNotFoundException(
                $"Inventory item '{request.InventoryItemId}' was not found.");

        if (!item.IsActive)
            throw new InvalidOperationException(
                $"Inventory item '{item.ItemCode}' is inactive and " +
                "cannot be stocked.");

        var location = await _repository.GetStorageLocationByIdAsync(
            request.StorageLocationId,
            cancellationToken);

        if (location is null)
            throw new KeyNotFoundException(
                $"Storage location '{request.StorageLocationId}' was not found.");

        if (!location.IsActive)
            throw new InvalidOperationException(
                "Stock cannot be created in an inactive storage location.");

        var aggregateBalance = await _repository.GetStockBalanceByItemIdAsync(
            request.InventoryItemId,
            cancellationToken);

        await EnsureAggregateMatchesLocationTotalAsync(
            request.InventoryItemId,
            aggregateBalance,
            "Creating stock",
            cancellationToken);

        var locationBalances =
            await _repository.GetLocationStockBalancesByItemIdAsync(
                request.InventoryItemId,
                cancellationToken);

        var hasExistingStock =
            (aggregateBalance?.QuantityOnHand ?? 0m) > 0m ||
            locationBalances.Any(balance => balance.QuantityOnHand > 0m);

        if (hasExistingStock)
        {
            throw new InvalidOperationException(
                $"Inventory item '{item.ItemCode}' already has stock on hand. " +
                "Use Receive stock to add more stock instead.");
        }

        var balance = await _repository.GetLocationStockBalanceAsync(
            request.InventoryItemId,
            request.StorageLocationId,
            cancellationToken);

        if (balance is null)
        {
            balance = new InventoryLocationStockBalance(
                request.InventoryItemId,
                request.StorageLocationId);

            await _repository.AddLocationStockBalanceAsync(
                balance,
                cancellationToken);
        }

        if (aggregateBalance is null)
        {
            aggregateBalance = new InventoryStockBalance(
                request.InventoryItemId);

            await _repository.AddStockBalanceAsync(
                aggregateBalance,
                cancellationToken);
        }

        var quantityBefore = balance.QuantityOnHand;

        balance.IncreaseStock(request.QuantityOnHand);
        aggregateBalance.IncreaseStock(request.QuantityOnHand);

        item.ChangeReorderLevel(request.ReorderLevel);

        var referenceNumber =
            $"OPENING-{item.StockNumber}-{Guid.NewGuid():N}";

        var remarks = string.IsNullOrWhiteSpace(request.Remarks)
            ? "Opening stock entry"
            : request.Remarks.Trim();

        var transaction = new InventoryStockTransaction(
            request.InventoryItemId,
            InventoryStockTransactionType.StockIn,
            request.QuantityOnHand,
            quantityBefore,
            balance.QuantityOnHand,
            referenceNumber,
            remarks);

        transaction.AssignStorageLocation(request.StorageLocationId);

        await _repository.AddStockTransactionAsync(
            transaction,
            cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return new InventoryStockBalanceSummaryResponse(
            item.Id,
            item.ItemCode,
            item.StockNumber,
            item.Name,
            aggregateBalance.QuantityOnHand,
            item.ReorderLevel,
            item.IsActive,
            aggregateBalance.LastUpdatedUtc);
    }

    public async Task<InventoryLocationStockBalance> ReceiveStockAtLocationAsync(
        ReceiveStockAtLocationRequest request,
        CancellationToken cancellationToken = default)
        {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);


        if (request.InventoryItemId == Guid.Empty)
            throw new ArgumentException("Inventory item ID is required.");

        if (request.StorageLocationId == Guid.Empty)
            throw new ArgumentException("Storage location ID is required.");

        if (request.Quantity <= 0)
            throw new ArgumentException("Received quantity must be greater than zero.");

        if (string.IsNullOrWhiteSpace(request.ReferenceNumber))
            throw new ArgumentException(
                "Reference number is required for stock receiving.");

        var existingTransactions =
    await _repository.GetTransactionsByReferenceAsync(
        request.ReferenceNumber,
        cancellationToken);

        if (existingTransactions.Any(x =>
                x.InventoryItemId == request.InventoryItemId &&
                x.StorageLocationId == request.StorageLocationId &&
                x.TransactionType == InventoryStockTransactionType.StockIn))
        {
            throw new InvalidOperationException(
                $"Stock receiving reference '{request.ReferenceNumber}' has already been processed.");
        }

        var item = await _repository.GetItemByIdAsync(
            request.InventoryItemId,
            cancellationToken);

        if (item is null)
            throw new KeyNotFoundException(
                $"Inventory item '{request.InventoryItemId}' was not found.");

        if (!item.IsActive)
            throw new InvalidOperationException(
                $"Inventory item '{item.ItemCode}' is inactive and " +
                "cannot receive stock.");

        var location = await _repository.GetStorageLocationByIdAsync(
            request.StorageLocationId,
            cancellationToken);

        if (location is null)
            throw new KeyNotFoundException(
                $"Storage location '{request.StorageLocationId}' was not found.");

        if (!location.IsActive)
            throw new InvalidOperationException(
                "Stock cannot be received into an inactive storage location.");

        // The aggregate balance is the total quantity across all storage
        // locations. It is updated in the same save operation as the
        // location balance so the two views cannot diverge for new receipts.
        var aggregateBalance = await _repository.GetStockBalanceByItemIdAsync(
            request.InventoryItemId,
            cancellationToken);

        // A receipt adds the same quantity to both balances, so a mismatch
        // that already exists would simply survive it. The existing
        // consistency rule therefore blocks the receipt before either
        // balance or any transaction is changed.
        await EnsureAggregateMatchesLocationTotalAsync(
            request.InventoryItemId,
            aggregateBalance,
            "Receiving stock",
            cancellationToken);

        var balance = await _repository.GetLocationStockBalanceAsync(
            request.InventoryItemId,
            request.StorageLocationId,
            cancellationToken);

        if (balance is null)
        {
            balance = new InventoryLocationStockBalance(
                request.InventoryItemId,
                request.StorageLocationId);

            await _repository.AddLocationStockBalanceAsync(
                balance,
                cancellationToken);
        }

        if (aggregateBalance is null)
        {
            aggregateBalance = new InventoryStockBalance(
                request.InventoryItemId);

            await _repository.AddStockBalanceAsync(
                aggregateBalance,
                cancellationToken);
        }

        var quantityBefore = balance.QuantityOnHand;

        balance.IncreaseStock(request.Quantity);
        aggregateBalance.IncreaseStock(request.Quantity);

        var transaction = new InventoryStockTransaction(
            request.InventoryItemId,
            InventoryStockTransactionType.StockIn,
            request.Quantity,
            quantityBefore,
            balance.QuantityOnHand,
            request.ReferenceNumber,
            request.Remarks);

        transaction.AssignStorageLocation(request.StorageLocationId);

        await _repository.AddStockTransactionAsync(
            transaction,
            cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return balance;
    }
    public async Task<InventoryLocationStockBalance> IssueStockAtLocationAsync(
        IssueStockAtLocationRequest request,
        CancellationToken cancellationToken = default)
        {
            var access = await EnsureAccessContextAsync(cancellationToken);

            ArgumentNullException.ThrowIfNull(request);

            if (request.InventoryItemId == Guid.Empty)
                throw new ArgumentException("Inventory item ID is required.");

            if (request.StorageLocationId == Guid.Empty)
                throw new ArgumentException("Storage location ID is required.");

            if (request.Quantity <= 0)
                throw new ArgumentException("Issued quantity must be greater than zero.");

            var item = await _repository.GetItemByIdAsync(
                request.InventoryItemId,
                cancellationToken);

            if (item is null)
                throw new KeyNotFoundException(
                    $"Inventory item '{request.InventoryItemId}' was not found.");

            if (!item.IsActive)
                throw new InvalidOperationException(
                    $"Inventory item '{item.ItemCode}' is inactive and " +
                    "cannot issue stock.");

            var location = await _repository.GetStorageLocationByIdAsync(
                request.StorageLocationId,
                cancellationToken);

            if (location is null)
                throw new KeyNotFoundException(
                    $"Storage location '{request.StorageLocationId}' was not found.");

            if (!location.IsActive)
                throw new InvalidOperationException(
                    "Stock cannot be issued from an inactive storage location.");

            var balance = await _repository.GetLocationStockBalanceAsync(
                request.InventoryItemId,
                request.StorageLocationId,
                cancellationToken);

            if (balance is null)
                throw new InvalidOperationException(
                    "No stock balance exists for this item at the selected location.");

            if (balance.QuantityOnHand < request.Quantity)
                throw new InvalidOperationException(
                    $"Insufficient stock at this location. Requested: {request.Quantity}, " +
                    $"Available: {balance.QuantityOnHand}.");

            // The aggregate balance must also cover the issue. This protects
            // against the aggregate going negative when location and aggregate
            // balances are out of step.
            var aggregateBalance = await _repository.GetStockBalanceByItemIdAsync(
                request.InventoryItemId,
                cancellationToken);

            // The aggregate balance is authoritative only when it equals the
            // sum of every location balance. A mismatch means earlier data was
            // changed outside the location-aware operations, so no further
            // stock may be issued until it is reconciled.
            await EnsureAggregateMatchesLocationTotalAsync(
                request.InventoryItemId,
                aggregateBalance,
                "Issuing stock",
                cancellationToken);

            if (aggregateBalance is null ||
                aggregateBalance.QuantityOnHand < request.Quantity)
            {
                throw new InvalidOperationException(
                    $"Insufficient aggregate stock for inventory item " +
                    $"'{request.InventoryItemId}'. Requested: {request.Quantity}, " +
                    $"Available: {aggregateBalance?.QuantityOnHand ?? 0m}.");
            }

            var quantityBefore = balance.QuantityOnHand;
            var aggregateQuantityBefore = aggregateBalance.QuantityOnHand;

            balance.DecreaseStock(request.Quantity);
            aggregateBalance.DecreaseStock(request.Quantity);

            var transaction = new InventoryStockTransaction(
                request.InventoryItemId,
                InventoryStockTransactionType.StockOut,
                request.Quantity,
                quantityBefore,
                balance.QuantityOnHand,
                request.ReferenceNumber,
                request.Remarks);

            transaction.AssignStorageLocation(request.StorageLocationId);

            await _repository.AddStockTransactionAsync(
                transaction,
                cancellationToken);

            await _repository.SaveChangesAsync(cancellationToken);

            await NotifyStockWarningTransitionAsync(
                item,
                transaction.Id,
                access.EmployeeId,
                aggregateQuantityBefore,
                aggregateBalance.QuantityOnHand,
                cancellationToken);

            return balance;
    }

    public async Task TransferStockBetweenLocationsAsync(
        TransferStockRequest request,
        CancellationToken cancellationToken = default)
        {
            var access = await EnsureAccessContextAsync(cancellationToken);

            ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.ReferenceNumber))
            throw new ArgumentException(
                "Reference number is required for stock transfer.");

        if (request.InventoryItemId == Guid.Empty)
                throw new ArgumentException("Inventory item ID is required.");

            if (request.SourceStorageLocationId == Guid.Empty)
                throw new ArgumentException("Source storage location ID is required.");

            if (request.DestinationStorageLocationId == Guid.Empty)
                throw new ArgumentException("Destination storage location ID is required.");

            if (request.SourceStorageLocationId == request.DestinationStorageLocationId)
                throw new ArgumentException(
                    "Source and destination storage locations must be different.");

            if (request.Quantity <= 0)
                throw new ArgumentException("Transfer quantity must be greater than zero.");

        var existingTransactions =
            await _repository.GetTransactionsByReferenceAsync(
                request.ReferenceNumber,
                cancellationToken);

            if (existingTransactions.Any(x =>
                    x.InventoryItemId == request.InventoryItemId &&
                    x.TransactionType == InventoryStockTransactionType.StockOut))
            {
                throw new InvalidOperationException(
                    $"Stock transfer reference '{request.ReferenceNumber}' has already been processed.");
            }

        var item = await _repository.GetItemByIdAsync(
                request.InventoryItemId,
                cancellationToken);

            if (item is null)
                throw new KeyNotFoundException(
                    $"Inventory item '{request.InventoryItemId}' was not found.");

            var sourceLocation = await _repository.GetStorageLocationByIdAsync(
                request.SourceStorageLocationId,
                cancellationToken);

            if (sourceLocation is null)
                throw new KeyNotFoundException(
                    $"Source storage location '{request.SourceStorageLocationId}' was not found.");

            var destinationLocation = await _repository.GetStorageLocationByIdAsync(
                request.DestinationStorageLocationId,
                cancellationToken);

            if (destinationLocation is null)
                throw new KeyNotFoundException(
                    $"Destination storage location '{request.DestinationStorageLocationId}' was not found.");

            if (!sourceLocation.IsActive || !destinationLocation.IsActive)
                throw new InvalidOperationException(
                    "Stock can only be transferred between active storage locations.");

            var sourceBalance = await _repository.GetLocationStockBalanceAsync(
                request.InventoryItemId,
                request.SourceStorageLocationId,
                cancellationToken);

            if (sourceBalance is null)
                throw new InvalidOperationException(
                    "No stock balance exists at the source storage location.");

            if (sourceBalance.QuantityOnHand < request.Quantity)
                throw new InvalidOperationException(
                    $"Insufficient stock at the source location. Requested: {request.Quantity}, " +
                    $"Available: {sourceBalance.QuantityOnHand}.");

            var destinationBalance = await _repository.GetLocationStockBalanceAsync(
                request.InventoryItemId,
                request.DestinationStorageLocationId,
                cancellationToken);

            if (destinationBalance is null)
            {
                destinationBalance = new InventoryLocationStockBalance(
                    request.InventoryItemId,
                    request.DestinationStorageLocationId);

                await _repository.AddLocationStockBalanceAsync(
                    destinationBalance,
                    cancellationToken);
            }

            var sourceQuantityBefore = sourceBalance.QuantityOnHand;
            var destinationQuantityBefore = destinationBalance.QuantityOnHand;

            sourceBalance.DecreaseStock(request.Quantity);
            destinationBalance.IncreaseStock(request.Quantity);

            var sourceTransaction = new InventoryStockTransaction(
                request.InventoryItemId,
                InventoryStockTransactionType.StockOut,
                request.Quantity,
                sourceQuantityBefore,
                sourceBalance.QuantityOnHand,
                request.ReferenceNumber,
                request.Remarks ?? "Stock transfer out");

            sourceTransaction.AssignStorageLocation(
                request.SourceStorageLocationId);

            var destinationTransaction = new InventoryStockTransaction(
                request.InventoryItemId,
                InventoryStockTransactionType.StockIn,
                request.Quantity,
                destinationQuantityBefore,
                destinationBalance.QuantityOnHand,
                request.ReferenceNumber,
                request.Remarks ?? "Stock transfer in");

            destinationTransaction.AssignStorageLocation(
                request.DestinationStorageLocationId);

            await _repository.AddStockTransactionAsync(
                sourceTransaction,
                cancellationToken);

            await _repository.AddStockTransactionAsync(
                destinationTransaction,
                cancellationToken);

            await _repository.SaveChangesAsync(cancellationToken);

            await NotifyAsync(
                new InventoryNotification(
                    InventoryNotificationKind.StockTransferCompleted,
                    sourceTransaction.Id,
                    item.Id,
                    item.ItemCode,
                    item.Name,
                    access.EmployeeId,
                    QuantityChanged: request.Quantity,
                    SourceLocation: FormatLocation(sourceLocation),
                    DestinationLocation: FormatLocation(destinationLocation),
                    ReferenceNumber: request.ReferenceNumber),
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryStockTransaction>>
        GetLocationStockTransactionsAsync(
            Guid inventoryItemId,
            Guid storageLocationId,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccessContextAsync(cancellationToken);

            if (inventoryItemId == Guid.Empty)
                throw new ArgumentException("Inventory item ID is required.");

            if (storageLocationId == Guid.Empty)
                throw new ArgumentException("Storage location ID is required.");

            var item = await _repository.GetItemByIdAsync(
                inventoryItemId,
                cancellationToken);

            if (item is null)
                throw new KeyNotFoundException(
                    $"Inventory item '{inventoryItemId}' was not found.");

            var location = await _repository.GetStorageLocationByIdAsync(
                storageLocationId,
                cancellationToken);

            if (location is null)
                throw new KeyNotFoundException(
                    $"Storage location '{storageLocationId}' was not found.");

        return await _repository.GetLocationStockTransactionsAsync(
            inventoryItemId,
            storageLocationId,
            cancellationToken);
    }

    public async Task<InventoryLocationStockSummaryResponse>
        GetInventoryLocationStockSummaryAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccessContextAsync(cancellationToken);

            if (inventoryItemId == Guid.Empty)
                throw new ArgumentException("Inventory item ID is required.");

            var item = await _repository.GetItemByIdAsync(
                inventoryItemId,
                cancellationToken);

            if (item is null)
                throw new KeyNotFoundException(
                    $"Inventory item '{inventoryItemId}' was not found.");

            var balances = await _repository.GetLocationStockBalancesByItemIdAsync(
                inventoryItemId,
                cancellationToken);

            var locations = balances
                .Select(balance =>
                    new InventoryLocationStockSummaryLocationResponse(
                        balance.StorageLocationId,
                        balance.QuantityOnHand))
                .ToArray();

            return new InventoryLocationStockSummaryResponse(
                inventoryItemId,
                balances.Sum(balance => balance.QuantityOnHand),
                locations.Length,
                locations);
    }

    public async Task<InventoryLocationStockBalance>
        AdjustStockAtLocationAsync(
            AdjustStockAtLocationRequest request,
            CancellationToken cancellationToken = default)
        {
            var access = await EnsureAccessContextAsync(cancellationToken);

            ArgumentNullException.ThrowIfNull(request);

            if (request.InventoryItemId == Guid.Empty)
                throw new ArgumentException("Inventory item ID is required.");

            if (request.StorageLocationId == Guid.Empty)
                throw new ArgumentException("Storage location ID is required.");

            if (request.NewQuantity < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(request.NewQuantity),
                    "New quantity cannot be negative.");

            if (string.IsNullOrWhiteSpace(request.Remarks))
                throw new ArgumentException(
                    "Adjustment remarks are required.",
                    nameof(request.Remarks));

            var item = await _repository.GetItemByIdAsync(
                request.InventoryItemId,
                cancellationToken);

            if (item is null)
                throw new KeyNotFoundException(
                    $"Inventory item '{request.InventoryItemId}' was not found.");

            if (!item.IsActive)
                throw new InvalidOperationException(
                    $"Inventory item '{item.ItemCode}' is inactive and " +
                    "cannot be adjusted.");

            var location = await _repository.GetStorageLocationByIdAsync(
                request.StorageLocationId,
                cancellationToken);

            if (location is null)
                throw new KeyNotFoundException(
                    $"Storage location '{request.StorageLocationId}' was not found.");

            if (!location.IsActive)
                throw new InvalidOperationException(
                    "Cannot adjust stock at an inactive storage location.");

            var balance = await _repository.GetLocationStockBalanceAsync(
                request.InventoryItemId,
                request.StorageLocationId,
                cancellationToken);

            if (balance is null)
                throw new InvalidOperationException(
                    "No stock balance exists for this item at the specified location. Receive stock first.");

            var quantityBefore = balance.QuantityOnHand;

            if (quantityBefore == request.NewQuantity)
                throw new InvalidOperationException(
                    "The new quantity is the same as the current quantity.");

            var adjustmentDelta = request.NewQuantity - quantityBefore;

            // The aggregate balance follows the same adjustment difference as
            // the location balance. It is loaded and validated before either
            // balance is changed so an invalid adjustment leaves both intact.
            var aggregateBalance = await _repository.GetStockBalanceByItemIdAsync(
                request.InventoryItemId,
                cancellationToken);

            // An adjustment keeps the difference between the aggregate and
            // the location total unchanged, so a mismatch that already
            // exists would survive it. Reject the adjustment before either
            // balance or the transaction is written.
            await EnsureAggregateMatchesLocationTotalAsync(
                request.InventoryItemId,
                aggregateBalance,
                "Adjusting stock",
                cancellationToken);

            var aggregateQuantityBefore =
                aggregateBalance?.QuantityOnHand ?? 0m;

            if (adjustmentDelta > 0m)
            {
                if (aggregateBalance is null)
                {
                    aggregateBalance = new InventoryStockBalance(
                        request.InventoryItemId);

                    await _repository.AddStockBalanceAsync(
                        aggregateBalance,
                        cancellationToken);
                }

                aggregateBalance.IncreaseStock(adjustmentDelta);
            }
            else
            {
                var decreaseQuantity = Math.Abs(adjustmentDelta);

                if (aggregateBalance is null ||
                    aggregateBalance.QuantityOnHand < decreaseQuantity)
                {
                    throw new InvalidOperationException(
                        $"Adjusting the location balance would make aggregate " +
                        $"stock negative for inventory item " +
                        $"'{request.InventoryItemId}'. Current aggregate: " +
                        $"{aggregateBalance?.QuantityOnHand ?? 0m}, " +
                        $"reduction: {decreaseQuantity}.");
                }

                aggregateBalance.DecreaseStock(decreaseQuantity);
            }

            balance.AdjustStock(request.NewQuantity);

            var transaction = new InventoryStockTransaction(
                request.InventoryItemId,
                InventoryStockTransactionType.Adjustment,
                Math.Abs(adjustmentDelta),
                quantityBefore,
                request.NewQuantity,
                null,
                request.Remarks.Trim());

            transaction.AssignStorageLocation(request.StorageLocationId);

            await _repository.AddStockTransactionAsync(
                transaction,
                cancellationToken);

            await _repository.SaveChangesAsync(cancellationToken);

            var aggregateQuantityAfter =
                aggregateBalance?.QuantityOnHand ?? 0m;
            var adjustmentReducedStock = request.NewQuantity < quantityBefore;
            var isImportantAdjustment =
                adjustmentReducedStock ||
                aggregateQuantityAfter <= 0m ||
                (item.ReorderLevel > 0m &&
                 aggregateQuantityAfter <= item.ReorderLevel);

            if (isImportantAdjustment)
            {
                await NotifyAsync(
                    new InventoryNotification(
                        InventoryNotificationKind.StockAdjustmentCompleted,
                        transaction.Id,
                        item.Id,
                        item.ItemCode,
                        item.Name,
                        access.EmployeeId,
                        PreviousQuantity: quantityBefore,
                        NewQuantity: request.NewQuantity,
                        StorageLocation: FormatLocation(location),
                        Detail: request.Remarks.Trim()),
                    cancellationToken);
            }

            await NotifyStockWarningTransitionAsync(
                item,
                transaction.Id,
                access.EmployeeId,
                aggregateQuantityBefore,
                aggregateQuantityAfter,
                cancellationToken);

            return balance;
        }

    public async Task IssueStockAtLocationBatchAsync(
    IssueStockAtLocationBatchRequest request,
    CancellationToken cancellationToken = default)
    {
        var access = await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.ReferenceNumber))
            throw new ArgumentException("A reference number is required.");

        if (request.Items is null || request.Items.Count == 0)
            throw new ArgumentException(
                "At least one stock issue item is required.");

        var referenceNumber = request.ReferenceNumber.Trim();

        // Validate every line before combining quantities.
        foreach (var item in request.Items)
        {
            if (item.InventoryItemId == Guid.Empty)
                throw new ArgumentException("Inventory item ID is required.");

            if (item.StorageLocationId == Guid.Empty)
                throw new ArgumentException("Storage location ID is required.");

            if (item.Quantity <= 0)
                throw new ArgumentException(
                    "Every issued quantity must be greater than zero.");
        }

        // Combine duplicate lines for the same item and storage location.
        var groupedRequests = request.Items
            .GroupBy(x => (x.InventoryItemId, x.StorageLocationId))
            .Select(group => new
            {
                group.Key.InventoryItemId,
                group.Key.StorageLocationId,
                Quantity = group.Sum(x => x.Quantity)
            })
            .ToArray();

        // Check for an existing stock issue using the same reference.
        var existingTransactions = new List<InventoryStockTransaction>();

        foreach (var inventoryItemId in groupedRequests
                     .Select(x => x.InventoryItemId)
                     .Distinct())
        {
            var transactions =
                await _repository.GetStockTransactionsByItemIdAsync(
                    inventoryItemId,
                    cancellationToken);

            existingTransactions.AddRange(
                transactions.Where(transaction =>
                    transaction.ReferenceNumber == referenceNumber &&
                    transaction.TransactionType ==
                        InventoryStockTransactionType.StockOut));
        }

        if (existingTransactions.Count > 0)
        {
            var existingByLocation = existingTransactions
                .GroupBy(transaction =>
                    (transaction.InventoryItemId,
                     transaction.StorageLocationId))
                .ToDictionary(group => group.Key, group => group.ToArray());

            if (existingTransactions.Count != groupedRequests.Length)
                throw new InvalidOperationException(
                    $"A partial stock issue already exists for reference " +
                    $"'{referenceNumber}'. Manual reconciliation is required.");

            foreach (var item in groupedRequests)
            {
                var key = (item.InventoryItemId, item.StorageLocationId);

                if (!existingByLocation.TryGetValue(key, out var matches) ||
                    matches.Length != 1 ||
                    matches[0].Quantity != item.Quantity)
                {
                    throw new InvalidOperationException(
                        $"The existing stock issue for reference " +
                        $"'{referenceNumber}' does not match this batch.");
                }
            }

            // The matching batch was already issued. Do not deduct stock again.
            return;
        }

        // Validate all items, locations, and balances before changing any balance.
        var balances =
            new Dictionary<(Guid InventoryItemId, Guid StorageLocationId),
                InventoryLocationStockBalance>();
        var inventoryItems = new Dictionary<Guid, InventoryItem>();

        foreach (var item in groupedRequests)
        {
            var inventoryItem = await _repository.GetItemByIdAsync(
                item.InventoryItemId,
                cancellationToken);

            if (inventoryItem is null)
                throw new KeyNotFoundException(
                    $"Inventory item '{item.InventoryItemId}' was not found.");

            inventoryItems[item.InventoryItemId] = inventoryItem;

            if (!inventoryItem.IsActive)
                throw new InvalidOperationException(
                    $"Inventory item '{inventoryItem.ItemCode}' is inactive " +
                    "and cannot issue stock.");

            var location = await _repository.GetStorageLocationByIdAsync(
                item.StorageLocationId,
                cancellationToken);

            if (location is null)
                throw new KeyNotFoundException(
                    $"Storage location '{item.StorageLocationId}' was not found.");

            if (!location.IsActive)
                throw new InvalidOperationException(
                    $"Storage location '{item.StorageLocationId}' is inactive.");

            var balance = await _repository.GetLocationStockBalanceAsync(
                item.InventoryItemId,
                item.StorageLocationId,
                cancellationToken);

            if (balance is null || balance.QuantityOnHand < item.Quantity)
            {
                throw new InvalidOperationException(
                    $"Insufficient stock for item '{item.InventoryItemId}' " +
                    $"at location '{item.StorageLocationId}'.");
            }

            balances.Add(
                (item.InventoryItemId, item.StorageLocationId),
                balance);
        }

        // Validate aggregate balances once per inventory item. A batch may
        // issue the same item from several locations, so the aggregate must
        // cover the total quantity, not each line independently.
        var aggregateQuantities = groupedRequests
            .GroupBy(item => item.InventoryItemId)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => item.Quantity));

        var aggregateBalances =
            new Dictionary<Guid, InventoryStockBalance>();
        var aggregateQuantitiesBefore = new Dictionary<Guid, decimal>();

        foreach (var aggregateRequest in aggregateQuantities)
        {
            var aggregateBalance =
                await _repository.GetStockBalanceByItemIdAsync(
                    aggregateRequest.Key,
                    cancellationToken);

            if (aggregateBalance is null ||
                aggregateBalance.QuantityOnHand < aggregateRequest.Value)
            {
                throw new InvalidOperationException(
                    $"Insufficient aggregate stock for inventory item " +
                    $"'{aggregateRequest.Key}'. Requested: " +
                    $"{aggregateRequest.Value}, Available: " +
                    $"{aggregateBalance?.QuantityOnHand ?? 0m}.");
            }

            aggregateQuantitiesBefore.Add(
                aggregateRequest.Key,
                aggregateBalance.QuantityOnHand);
            aggregateBalances.Add(
                aggregateRequest.Key,
                aggregateBalance);
        }

        // Apply the aggregate deductions once per inventory item.
        foreach (var aggregateRequest in aggregateQuantities)
        {
            aggregateBalances[aggregateRequest.Key]
                .DecreaseStock(aggregateRequest.Value);
        }

        var transactionIdsByItem = new Dictionary<Guid, Guid>();

        // Apply the deductions and create the corresponding stock transactions.
        foreach (var item in groupedRequests)
        {
            var balance = balances[
                (item.InventoryItemId, item.StorageLocationId)];

            var quantityBefore = balance.QuantityOnHand;

            balance.DecreaseStock(item.Quantity);

            var transaction = new InventoryStockTransaction(
                item.InventoryItemId,
                InventoryStockTransactionType.StockOut,
                item.Quantity,
                quantityBefore,
                balance.QuantityOnHand,
                referenceNumber,
                request.Remarks);

            transaction.AssignStorageLocation(item.StorageLocationId);

            transactionIdsByItem.TryAdd(item.InventoryItemId, transaction.Id);

            await _repository.AddStockTransactionAsync(
                transaction,
                cancellationToken);
        }

        // Persist all balance changes and transactions together.
        await _repository.SaveChangesAsync(cancellationToken);

        foreach (var itemId in groupedRequests
                     .Select(requestItem => requestItem.InventoryItemId)
                     .Distinct())
        {
            await NotifyStockWarningTransitionAsync(
                inventoryItems[itemId],
                transactionIdsByItem[itemId],
                access.EmployeeId,
                aggregateQuantitiesBefore[itemId],
                aggregateBalances[itemId].QuantityOnHand,
                cancellationToken);
        }
    }


    public async Task<InventoryItem?> UpdateItemAsync(
        Guid id,
        UpdateInventoryItemRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory item ID is required.",
                nameof(id));
        }

        var item = await _repository.GetItemByIdAsync(
            id,
            cancellationToken);

        if (item is null)
            return null;

        if (request.CategoryId == Guid.Empty)
        {
            throw new ArgumentException(
                "Category is required.",
                nameof(request.CategoryId));
        }

        if (request.UnitOfMeasureId == Guid.Empty)
        {
            throw new ArgumentException(
                "Unit of measure is required.",
                nameof(request.UnitOfMeasureId));
        }

        var category = await _repository.GetCategoryByIdAsync(
            request.CategoryId,
            cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException(
                $"Category '{request.CategoryId}' was not found.");
        }

        // Keep existing references valid when a category was later
        // deactivated, but never assign an inactive category to another item.
        if (!category.IsActive && request.CategoryId != item.CategoryId)
        {
            throw new InvalidOperationException(
                "Cannot assign an item to an inactive category.");
        }

        var unit = await _repository.GetUnitOfMeasureByIdAsync(
            request.UnitOfMeasureId,
            cancellationToken);

        if (unit is null)
        {
            throw new KeyNotFoundException(
                $"Unit of measure '{request.UnitOfMeasureId}' was not found.");
        }

        if (!unit.IsActive && request.UnitOfMeasureId != item.UnitOfMeasureId)
        {
            throw new InvalidOperationException(
                "Cannot assign an inactive unit of measure to an item.");
        }

        string? newItemCode = null;

        if (request.ItemCode is not null)
        {
            newItemCode = request.ItemCode.Trim().ToUpperInvariant();

            if (newItemCode.Length == 0)
            {
                throw new ArgumentException(
                    "Item code is required.",
                    nameof(request.ItemCode));
            }

            if (newItemCode.Length > 50)
            {
                throw new ArgumentException(
                    "Item code cannot exceed 50 characters.",
                    nameof(request.ItemCode));
            }

            if (!string.Equals(
                    newItemCode,
                    item.ItemCode,
                    StringComparison.Ordinal) &&
                await _repository.ItemCodeExistsAsync(
                    newItemCode, cancellationToken))
            {
                throw new InvalidOperationException(
                    $"Inventory item code '{newItemCode}' already exists.");
            }
        }

        item.Update(
            request.Name,
            request.Description,
            request.CategoryId,
            request.UnitOfMeasureId,
            request.ReorderLevel);

        if (newItemCode is not null &&
            !string.Equals(
                newItemCode,
                item.ItemCode,
                StringComparison.Ordinal))
        {
            item.ChangeItemCode(newItemCode);
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return item;
    }

    public async Task<bool> DeactivateItemAsync(
    Guid id,
    CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory item ID is required.",
                nameof(id));
        }

        var item = await _repository.GetItemByIdAsync(
            id,
            cancellationToken);

        if (item is null)
            return false;

        if (!item.IsActive)
            throw new InvalidOperationException(
                "The inventory item is already inactive.");

        var stockBalance = await _repository.GetStockBalanceByItemIdAsync(
            id,
            cancellationToken);

        var locationBalances =
            await _repository.GetLocationStockBalancesByItemIdAsync(
                id,
                cancellationToken);

        var aggregateQuantity = stockBalance?.QuantityOnHand ?? 0m;

        var locationQuantity = locationBalances.Sum(
            balance => balance.QuantityOnHand);

        var quantityOnHand = Math.Max(
            aggregateQuantity,
            locationQuantity);

        if (quantityOnHand > 0)
            throw new InvalidOperationException(
                $"Cannot deactivate inventory item '{item.ItemCode}' " +
                $"because it still has {quantityOnHand} unit(s) on hand. " +
                "Issue or adjust the stock to zero first.");

        if (await _itemUsageLookup.IsItemOnOpenRequisitionAsync(
                id,
                cancellationToken))
            throw new InvalidOperationException(
                $"Cannot deactivate inventory item '{item.ItemCode}' " +
                "because it is referenced by an open requisition. " +
                "Complete, reject, or cancel the requisition first.");

        item.Deactivate();

        await _repository.SaveChangesAsync(cancellationToken);

        return true;
    }


    public async Task<bool> RestoreItemAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory item ID is required.",
                nameof(id));
        }

        var item = await _repository.GetItemByIdAsync(
            id,
            cancellationToken);

        if (item is null)
            return false;

        if (item.IsActive)
        {
            throw new InvalidOperationException(
                "The inventory item is already active.");
        }

        var category = await _repository.GetCategoryByIdAsync(
            item.CategoryId,
            cancellationToken);

        if (category is null || !category.IsActive)
        {
            throw new InvalidOperationException(
                $"Cannot restore inventory item '{item.ItemCode}' " +
                "because its category is missing or inactive. " +
                "Activate the category or assign an active category first.");
        }

        var unit = await _repository.GetUnitOfMeasureByIdAsync(
            item.UnitOfMeasureId,
            cancellationToken);

        if (unit is null || !unit.IsActive)
        {
            throw new InvalidOperationException(
                $"Cannot restore inventory item '{item.ItemCode}' " +
                "because its unit of measure is missing or inactive. " +
                "Activate the unit or assign an active unit first.");
        }

        item.Activate();

        await _repository.SaveChangesAsync(cancellationToken);

        return true;
    }


    public async Task<bool> PermanentlyDeleteItemAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccessContextAsync(cancellationToken);

        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory item ID is required.",
                nameof(id));
        }

        var item = await _repository.GetItemByIdAsync(
            id,
            cancellationToken);

        if (item is null)
            return false;

        if (item.IsActive)
        {
            throw new InvalidOperationException(
                "Only inactive inventory items can be permanently deleted. " +
                "Deactivate the item first.");
        }

        var stockBalance = await _repository.GetStockBalanceByItemIdAsync(
            id,
            cancellationToken);

        var locationBalances =
            await _repository.GetLocationStockBalancesByItemIdAsync(
                id,
                cancellationToken);

        var stockTransactions =
            await _repository.GetStockTransactionsByItemIdAsync(
                id,
                cancellationToken);

        if (stockBalance is not null ||
            locationBalances.Count > 0 ||
            stockTransactions.Count > 0)
        {
            throw new InvalidOperationException(
                "This inventory item cannot be permanently deleted because " +
                "it has stock balance records or stock transaction history.");
        }

        if (await _itemUsageLookup.IsItemReferencedByHistoryAsync(
                id,
                cancellationToken))
            throw new InvalidOperationException(
                $"Cannot permanently delete inventory item '{item.ItemCode}' " +
                "because it is referenced by requisition, delivery, or PPMP " +
                "history. Deactivate the item instead to preserve those records.");

        await _repository.DeleteItemAsync(item, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return true;
    }

    private async Task NotifyStockWarningTransitionAsync(
        InventoryItem item,
        Guid eventId,
        Guid actorEmployeeId,
        decimal aggregateQuantityBefore,
        decimal aggregateQuantityAfter,
        CancellationToken cancellationToken)
    {
        InventoryNotificationKind? kind = null;

        if (aggregateQuantityAfter <= 0m && aggregateQuantityBefore > 0m)
        {
            kind = InventoryNotificationKind.OutOfStock;
        }
        else if (item.ReorderLevel > 0m &&
                 aggregateQuantityAfter > 0m &&
                 aggregateQuantityBefore > item.ReorderLevel &&
                 aggregateQuantityAfter <= item.ReorderLevel)
        {
            kind = InventoryNotificationKind.LowStock;
        }

        if (kind is null)
            return;

        await NotifyAsync(
            new InventoryNotification(
                kind.Value,
                eventId,
                item.Id,
                item.ItemCode,
                item.Name,
                actorEmployeeId,
                QuantityOnHand: aggregateQuantityAfter,
                ReorderLevel: item.ReorderLevel),
            cancellationToken);
    }

    private async Task NotifyAsync(
        InventoryNotification notification,
        CancellationToken cancellationToken)
    {
        if (_notificationSink is null)
            return;

        try
        {
            await _notificationSink.NotifyAsync(notification, cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // The stock change already committed. Notification delivery is
            // best effort and must never fail the inventory operation.
        }
    }

    private static string FormatLocation(StorageLocation location) =>
        $"{location.Code} - {location.Name}";

    private async Task EnsureAggregateMatchesLocationTotalAsync(
        Guid inventoryItemId,
        InventoryStockBalance? aggregateBalance,
        string operation,
        CancellationToken cancellationToken)
    {
        var locationBalances =
            await _repository.GetLocationStockBalancesByItemIdAsync(
                inventoryItemId,
                cancellationToken);

        var locationTotal = locationBalances.Sum(
            balance => balance.QuantityOnHand);

        var aggregateQuantity = aggregateBalance?.QuantityOnHand ?? 0m;

        if (aggregateQuantity != locationTotal)
        {
            throw new InvalidOperationException(
                $"Inventory item '{inventoryItemId}' has inconsistent stock " +
                $"balances. Aggregate quantity is {aggregateQuantity}, but the " +
                $"storage locations total {locationTotal}. {operation} is " +
                "blocked until the balances are reconciled.");
        }
    }

    private static void ValidateWarehouseCode(string code)
    {
        if (code.Length == 0)
        {
            throw new ArgumentException(
                "Warehouse code is required.",
                nameof(CreateWarehouseRequest.Code));
        }

        if (code.Length > 30)
        {
            throw new ArgumentException(
                "Warehouse code cannot exceed 30 characters.",
                nameof(CreateWarehouseRequest.Code));
        }
    }

    private static void ValidateWarehouseDetails(
        string name,
        string? description)
    {
        var normalizedName = name?.Trim() ?? string.Empty;

        if (normalizedName.Length == 0)
        {
            throw new ArgumentException(
                "Warehouse name is required.",
                nameof(CreateWarehouseRequest.Name));
        }

        if (normalizedName.Length > 150)
        {
            throw new ArgumentException(
                "Warehouse name cannot exceed 150 characters.",
                nameof(CreateWarehouseRequest.Name));
        }

        if (description?.Trim().Length > 500)
        {
            throw new ArgumentException(
                "Warehouse description cannot exceed 500 characters.",
                nameof(CreateWarehouseRequest.Description));
        }
    }

    private static void ValidateStorageLocationCode(string code)
    {
        if (code.Length == 0)
        {
            throw new ArgumentException(
                "Storage location code is required.",
                nameof(CreateStorageLocationRequest.Code));
        }

        if (code.Length > 30)
        {
            throw new ArgumentException(
                "Storage location code cannot exceed 30 characters.",
                nameof(CreateStorageLocationRequest.Code));
        }
    }

    private static void ValidateStorageLocationDetails(
        string name,
        string? description)
    {
        var normalizedName = name?.Trim() ?? string.Empty;

        if (normalizedName.Length == 0)
        {
            throw new ArgumentException(
                "Storage location name is required.",
                nameof(CreateStorageLocationRequest.Name));
        }

        if (normalizedName.Length > 150)
        {
            throw new ArgumentException(
                "Storage location name cannot exceed 150 characters.",
                nameof(CreateStorageLocationRequest.Name));
        }

        if (description?.Trim().Length > 500)
        {
            throw new ArgumentException(
                "Storage location description cannot exceed 500 characters.",
                nameof(CreateStorageLocationRequest.Description));
        }
    }

    private static string? NormalizeStockStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
            return null;

        var normalizedStatus = status
            .Trim()
            .Replace("-", string.Empty)
            .Replace("_", string.Empty)
            .Replace(" ", string.Empty)
            .ToLowerInvariant();

        return normalizedStatus switch
        {
            "instock" => InventoryStockStatuses.InStock,
            "lowstock" => InventoryStockStatuses.LowStock,
            "outofstock" => InventoryStockStatuses.OutOfStock,
            _ => throw new ArgumentException(
                $"Unsupported stock status '{status}'. Use InStock, " +
                "LowStock, or OutOfStock.",
                nameof(status))
        };
    }





}
