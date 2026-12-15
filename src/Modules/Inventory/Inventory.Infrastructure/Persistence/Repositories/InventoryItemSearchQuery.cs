using Inventory.Application.Search;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.Repositories;

public sealed class InventoryItemSearchQuery(
    InventoryDbContext context) : IInventoryItemSearchQuery
{
    public async Task<IReadOnlyList<InventoryItemSearchResult>> SearchAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var term = (query ?? string.Empty).Trim().ToLowerInvariant();

        if (term.Length == 0 || limit <= 0)
        {
            return [];
        }

        var rows = await (
            from item in context.InventoryItems.AsNoTracking()
            join category in context.InventoryCategories.AsNoTracking()
                on item.CategoryId equals category.Id
            where item.ItemCode.ToLower().Contains(term)
                  || item.StockNumber.ToLower().Contains(term)
                  || item.Name.ToLower().Contains(term)
                  || category.Name.ToLower().Contains(term)
            orderby item.Name, item.ItemCode
            select new
            {
                item.Id,
                item.ItemCode,
                item.StockNumber,
                item.Name,
                CategoryName = category.Name,
                item.IsActive
            })
            .Take(limit)
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new InventoryItemSearchResult(
                row.Id,
                row.ItemCode,
                row.StockNumber,
                row.Name,
                row.CategoryName,
                row.IsActive))
            .ToList();
    }
}
