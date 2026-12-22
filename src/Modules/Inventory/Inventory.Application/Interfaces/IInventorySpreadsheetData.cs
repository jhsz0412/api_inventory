using Inventory.Application.DTOs;
using Inventory.Domain.Entities;

namespace Inventory.Application.Interfaces;

public interface IInventorySpreadsheetData
{
    Task<IReadOnlyList<InventoryLocationStockBalance>> GetLocationBalancesAsync(
        CancellationToken cancellationToken);

    Task<InventorySpreadsheetImportResult> ImportInTransactionAsync(
        Func<Task<InventorySpreadsheetImportResult>> import,
        CancellationToken cancellationToken);
}

public sealed class InventorySpreadsheetConflictException(Exception innerException) : Exception(
    "Inventory changed during the import. No changes were saved. Refresh and retry.",
    innerException);
