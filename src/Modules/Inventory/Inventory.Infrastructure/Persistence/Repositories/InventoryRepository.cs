
using System.Data;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Domain.Entities;
using Microsoft.EntityFrameworkCore;


namespace Inventory.Infrastructure.Persistence.Repositories;

public sealed class InventoryRepository : IInventoryRepository
{
    private readonly InventoryDbContext _context;

    public InventoryRepository(InventoryDbContext context)
    {
        _context = context;

    }

    public async Task<InventoryCategory?> GetCategoryByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await _context.InventoryCategories
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryCategory>>
        GetCategoriesAsync(
            CancellationToken cancellationToken = default)
    {
        return await _context.InventoryCategories
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<UnitOfMeasure?> GetUnitOfMeasureByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await _context.UnitsOfMeasure
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<UnitOfMeasure>>
        GetUnitsOfMeasureAsync(
            CancellationToken cancellationToken = default)
    {
        return await _context.UnitsOfMeasure
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<InventoryItem?> GetItemByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await _context.InventoryItems
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);
    }

    public async Task<InventoryItem?> GetItemByStockNumberAsync(
        string stockNumber,
        CancellationToken cancellationToken = default)
    {
        return await _context.InventoryItems
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.StockNumber == stockNumber,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryItem>>
        GetItemsAsync(
            CancellationToken cancellationToken = default)
    {
        return await _context.InventoryItems
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryItem>> GetItemsByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
            return [];

        var distinctIds = ids.Distinct().ToArray();

        return await _context.InventoryItems
            .AsNoTracking()
            .Where(item => distinctIds.Contains(item.Id))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> CategoryCodeExistsAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        return _context.InventoryCategories
            .AnyAsync(
                x => x.Code == code.Trim().ToUpperInvariant(),
                cancellationToken);
    }

    public Task<bool> IsCategoryReferencedByItemsAsync(
        Guid categoryId,
        CancellationToken cancellationToken = default)
    {
        return _context.InventoryItems
            .AnyAsync(
                x => x.CategoryId == categoryId,
                cancellationToken);
    }

    public Task DeleteCategoryAsync(
        InventoryCategory category,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(category);

        _context.InventoryCategories.Remove(category);

        return Task.CompletedTask;
    }

    public Task<bool> UnitCodeExistsAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        return _context.UnitsOfMeasure
            .AnyAsync(
                x => x.Code == code.Trim().ToUpperInvariant(),
                cancellationToken);
    }

    public Task<bool> IsUnitOfMeasureReferencedByItemsAsync(
        Guid unitOfMeasureId,
        CancellationToken cancellationToken = default)
    {
        return _context.InventoryItems
            .AnyAsync(
                x => x.UnitOfMeasureId == unitOfMeasureId,
                cancellationToken);
    }

    public Task DeleteUnitOfMeasureAsync(
        UnitOfMeasure unit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unit);

        _context.UnitsOfMeasure.Remove(unit);

        return Task.CompletedTask;
    }

    public Task<bool> ItemCodeExistsAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        return _context.InventoryItems
            .AnyAsync(
                x => x.ItemCode == code.Trim().ToUpperInvariant(),
                cancellationToken);
    }

    public async Task<string> GetNextStockNumberAsync(
        CancellationToken cancellationToken = default)
    {
        // The unit tests use the in-memory provider, which cannot execute the
        // SQL Server MERGE statement. Production always takes the relational path.
        if (!_context.Database.IsRelational())
        {
            return await GetNextStockNumberInMemoryAsync(cancellationToken);
        }

        await using var transaction = _context.Database.CurrentTransaction is null
            ? await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken)
            : null;

        // MERGE with HOLDLOCK (inside a serializable transaction) serializes
        // concurrent reservations on the single counter row, so two callers can
        // never receive the same number.
        await _context.Database.ExecuteSqlRawAsync(
            """
            MERGE INTO dbo.InventoryItemNumberSequences WITH (HOLDLOCK) AS target
            USING (VALUES (1)) AS source ([Id])
            ON target.[Id] = source.[Id]
            WHEN MATCHED THEN
                UPDATE SET [LastNumber] = target.[LastNumber] + 1
            WHEN NOT MATCHED THEN
                INSERT ([Id], [LastNumber])
                VALUES (source.[Id], 1);
            """,
            Array.Empty<object>(),
            cancellationToken);

        var nextNumber = await _context.InventoryItemNumberSequences
            .AsNoTracking()
            .Where(x => x.Id == InventoryItemNumberSequence.SingletonId)
            .Select(x => x.LastNumber)
            .SingleAsync(cancellationToken);

        if (nextNumber > InventoryItemNumberSequence.MaximumStockNumber)
        {
            // Rolling back keeps the counter at its last valid value.
            throw new InvalidOperationException(
                "The inventory stock number sequence is exhausted. " +
                $"No stock number greater than {InventoryItemNumberSequence.MaximumStockNumber} " +
                "can be assigned.");
        }

        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        return InventoryItemNumberSequence.FormatStockNumber(nextNumber);
    }

    private async Task<string> GetNextStockNumberInMemoryAsync(
        CancellationToken cancellationToken)
    {
        var sequence = await _context.InventoryItemNumberSequences
            .SingleOrDefaultAsync(
                x => x.Id == InventoryItemNumberSequence.SingletonId,
                cancellationToken);

        if (sequence is null)
        {
            sequence = new InventoryItemNumberSequence(
                InventoryItemNumberSequence.SingletonId);

            _context.InventoryItemNumberSequences.Add(sequence);
        }

        var stockNumber = sequence.GetNextStockNumber();

        // Advance the counter immediately so the next reservation sees it.
        await _context.SaveChangesAsync(cancellationToken);

        return stockNumber;
    }

    public async Task AddCategoryAsync(
        InventoryCategory category,
        CancellationToken cancellationToken = default)
    {
        await _context.InventoryCategories.AddAsync(
            category,
            cancellationToken);
    }

    public async Task AddUnitOfMeasureAsync(
        UnitOfMeasure unit,
        CancellationToken cancellationToken = default)
    {
        await _context.UnitsOfMeasure.AddAsync(
            unit,
            cancellationToken);
    }

    public async Task AddItemAsync(
        InventoryItem item,
        CancellationToken cancellationToken = default)
    {
        await _context.InventoryItems.AddAsync(
            item,
            cancellationToken);
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
        {
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException exception)
            {
                throw new InvalidOperationException(
                    "Inventory data was changed by another request. " +
                    "Please refresh the data and try again.",
                    exception);
            }
            catch (DbUpdateException exception)
                when (exception.InnerException
                          is Microsoft.Data.SqlClient.SqlException sqlException
                      && (sqlException.Number == 2601
                          || sqlException.Number == 2627))
            {
                throw new InvalidOperationException(
                    "A duplicate value violates an inventory database constraint. " +
                    "Please verify the submitted data and try again.",
                    exception);
            }
        }



    public async Task<InventoryStockBalance?> GetStockBalanceByItemIdAsync(
    Guid inventoryItemId,
    CancellationToken cancellationToken = default)
    {
        return await _context.InventoryStockBalances
            .SingleOrDefaultAsync(
                x => x.InventoryItemId == inventoryItemId,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryStockBalanceSummaryResponse>>
        GetStockBalanceSummariesAsync(
            Guid? inventoryItemId,
            CancellationToken cancellationToken = default)
    {
        var items = _context.InventoryItems.AsNoTracking();

        if (inventoryItemId.HasValue)
        {
            items = items.Where(item => item.Id == inventoryItemId.Value);
        }

        // Order by the source column inside the query so EF Core can
        // translate the ORDER BY to SQL. Ordering the projected DTO member
        // (summary.ItemCode) is not translatable and failed at runtime.
        var query =
            from item in items
            join balance in _context.InventoryStockBalances.AsNoTracking()
                on item.Id equals balance.InventoryItemId into balances
            from balance in balances.DefaultIfEmpty()
            orderby item.ItemCode
            select new InventoryStockBalanceSummaryResponse(
                item.Id,
                item.ItemCode,
                item.StockNumber,
                item.Name,
                balance == null ? 0m : balance.QuantityOnHand,
                item.ReorderLevel,
                item.IsActive,
                balance == null ? (DateTime?)null : balance.LastUpdatedUtc);

        return await query.ToListAsync(cancellationToken);
    }

    public async Task AddStockBalanceAsync(
        InventoryStockBalance stockBalance,
        CancellationToken cancellationToken = default)
    {
        await _context.InventoryStockBalances.AddAsync(
            stockBalance,
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryStockTransaction>>
    GetStockTransactionsByItemIdAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        return await _context.InventoryStockTransactions
            .AsNoTracking()
            .Where(x => x.InventoryItemId == inventoryItemId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryStockTransaction>>
        GetStockTransactionsByItemIdOrderedAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
    {
        // Chronological order with a deterministic tie-break so running
        // balances can be computed consistently.
        return await _context.InventoryStockTransactions
            .AsNoTracking()
            .Where(x => x.InventoryItemId == inventoryItemId)
            .OrderBy(x => x.CreatedAtUtc)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task AddStockTransactionAsync(
        InventoryStockTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        await _context.InventoryStockTransactions.AddAsync(
            transaction,
            cancellationToken);
    }

    // Warehouse Methods

    public async Task<Warehouse?> GetWarehouseByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
        {
            return await _context.Warehouses
                .FirstOrDefaultAsync(
                    warehouse => warehouse.Id == id,
                    cancellationToken);
        }

    public async Task<IReadOnlyCollection<Warehouse>> GetWarehousesAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.Warehouses
            .AsNoTracking()
            .OrderBy(warehouse => warehouse.Code)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> WarehouseCodeExistsAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = code.Trim().ToUpperInvariant();

        return await _context.Warehouses
            .AnyAsync(
                warehouse => warehouse.Code == normalizedCode,
                cancellationToken);
    }

    public async Task AddWarehouseAsync(
        Warehouse warehouse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(warehouse);

        await _context.Warehouses.AddAsync(
            warehouse,
            cancellationToken);
    }

    public Task<bool> IsWarehouseReferencedByStorageLocationsAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default)
    {
        return _context.StorageLocations
            .AnyAsync(
                location => location.WarehouseId == warehouseId,
                cancellationToken);
    }

    public Task DeleteWarehouseAsync(
        Warehouse warehouse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(warehouse);

        _context.Warehouses.Remove(warehouse);

        return Task.CompletedTask;
    }

    // Storage location methods

    public async Task<StorageLocation?> GetStorageLocationByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await _context.StorageLocations
            .FirstOrDefaultAsync(
                location => location.Id == id,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<StorageLocation>>
        GetStorageLocationsByWarehouseIdAsync(
            Guid warehouseId,
            CancellationToken cancellationToken = default)
    {
        return await _context.StorageLocations
            .Where(location => location.WarehouseId == warehouseId)
            .OrderBy(location => location.Code)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<StorageLocation>>
        GetStorageLocationsAsync(
            Guid? warehouseId,
            CancellationToken cancellationToken = default)
    {
        var query = _context.StorageLocations.AsNoTracking();

        if (warehouseId.HasValue)
        {
            query = query.Where(
                location => location.WarehouseId == warehouseId.Value);
        }

        return await query
            .OrderBy(location => location.WarehouseId)
            .ThenBy(location => location.Code)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> StorageLocationCodeExistsAsync(
        Guid warehouseId,
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = code.Trim().ToUpperInvariant();

        return await _context.StorageLocations
            .AnyAsync(
                location =>
                    location.WarehouseId == warehouseId &&
                    location.Code == normalizedCode,
                cancellationToken);
    }

    public async Task AddStorageLocationAsync(
        StorageLocation location,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);

        await _context.StorageLocations.AddAsync(
            location,
            cancellationToken);
    }

    public Task<bool> HasLocationStockBalanceAsync(
        Guid storageLocationId,
        CancellationToken cancellationToken = default)
    {
        return _context.InventoryLocationStockBalances
            .AnyAsync(
                balance => balance.StorageLocationId == storageLocationId,
                cancellationToken);
    }

    public Task<bool> HasStockTransactionsForLocationAsync(
        Guid storageLocationId,
        CancellationToken cancellationToken = default)
    {
        return _context.InventoryStockTransactions
            .AnyAsync(
                transaction =>
                    transaction.StorageLocationId == storageLocationId,
                cancellationToken);
    }

    public Task DeleteStorageLocationAsync(
        StorageLocation location,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);

        _context.StorageLocations.Remove(location);

        return Task.CompletedTask;
    }

    // Location stock balance methods

    public async Task<InventoryLocationStockBalance?>
        GetLocationStockBalanceAsync(
            Guid inventoryItemId,
            Guid storageLocationId,
            CancellationToken cancellationToken = default)
    {
        return await _context.InventoryLocationStockBalances
            .SingleOrDefaultAsync(
                x => x.InventoryItemId == inventoryItemId
                    && x.StorageLocationId == storageLocationId,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryLocationStockBalance>>
        GetLocationStockBalancesByItemIdAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
    {
        return await _context.InventoryLocationStockBalances
            .AsNoTracking()
            .Where(x => x.InventoryItemId == inventoryItemId)
            .OrderBy(x => x.StorageLocationId)
            .ToListAsync(cancellationToken);
    }

    public async Task AddLocationStockBalanceAsync(
        InventoryLocationStockBalance balance,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(balance);

        await _context.InventoryLocationStockBalances
            .AddAsync(balance, cancellationToken);
    }


    public async Task<IReadOnlyCollection<InventoryStockTransaction>>
        GetLocationStockTransactionsAsync(
            Guid inventoryItemId,
            Guid storageLocationId,
            CancellationToken cancellationToken = default)
    {
        return await _context.InventoryStockTransactions
            .AsNoTracking()
            .Where(x =>
                x.InventoryItemId == inventoryItemId &&
                x.StorageLocationId == storageLocationId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<InventoryStockTransaction>>
    GetTransactionsByReferenceAsync(
        string referenceNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceNumber);

        var normalizedReference = referenceNumber.Trim();

        return await _context.InventoryStockTransactions
            .AsNoTracking()
            .Where(x => x.ReferenceNumber == normalizedReference)
            .OrderBy(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }
    public Task DeleteItemAsync(
    InventoryItem item,
    CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        _context.InventoryItems.Remove(item);

        return Task.CompletedTask;
    }

}
