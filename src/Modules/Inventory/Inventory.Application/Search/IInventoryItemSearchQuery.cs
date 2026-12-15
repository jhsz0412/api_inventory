namespace Inventory.Application.Search;

public sealed record InventoryItemSearchResult(
    Guid Id,
    string ItemCode,
    string StockNumber,
    string Name,
    string? CategoryName,
    bool IsActive);

/// <summary>
/// Read-only search contract owned by the Inventory module.
/// Inventory items are shared operational data and are not department-scoped.
/// </summary>
public interface IInventoryItemSearchQuery
{
    Task<IReadOnlyList<InventoryItemSearchResult>> SearchAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default);
}
