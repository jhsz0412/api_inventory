using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Inventory.Infrastructure.Spreadsheets;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

public class InventorySpreadsheetTests
{
    private static readonly string[] ItemHeaders =
        ["Item Code", "Name", "Category Code", "Unit Code", "Description", "Reorder Level", "Status"];
    private static readonly string[] LocationHeaders =
        ["Warehouse Code", "Storage Location Code", "Name", "Description", "Status"];
    private static readonly string[] StockHeaders =
        ["Item Code", "Category Code", "Unit Code", "Warehouse Code", "Storage Location Code",
            "Quantity On Hand", "Reorder Level", "Remarks"];

    [Theory]
    [InlineData(InventoryWorksheet.Categories, "Categories", "Category Code", true)]
    [InlineData(InventoryWorksheet.UnitsOfMeasure, "Units of Measure", "Unit Code", false)]
    [InlineData(InventoryWorksheet.Warehouses, "Warehouses", "Warehouse Code", true)]
    public async Task CatalogImport_CreatesByCodeAndRoundTrips(
        InventoryWorksheet sheet, string sheetName, string codeHeader, bool hasDescription)
    {
        await using var app = await SpreadsheetTestApp.CreateAsync();
        string[] headers = hasDescription
            ? [codeHeader, "Name", "Description", "Status"]
            : [codeHeader, "Name", "Status"];
        object?[] values = hasDescription
            ? ["NEW-01", "New record", "Description", "Active"]
            : ["NEW-01", "New record", "Active"];
        using var workbook = app.Workbook(sheetName, headers, values);
        var created = await app.Service.ImportAsync(sheet, workbook, default);
        Assert.Empty(created.Errors);
        Assert.Equal(1, created.Created);

        var export = await app.Service.ExportAsync(sheet, new("NEW-01", "active", null), default);
        using var exportStream = new MemoryStream(export.Content);
        var row = Assert.Single(app.Codec.Read(exportStream, sheetName, headers));
        Assert.Equal("NEW-01", row.Cells[codeHeader]);
        exportStream.Position = 0;
        var repeated = await app.Service.ImportAsync(sheet, exportStream, default);
        Assert.Empty(repeated.Errors);
        Assert.Equal(1, repeated.Unchanged);
    }

    [Fact]
    public async Task ItemImport_UsesCodesAndPreservesTheGeneratedStockNumberOnUpdate()
    {
        await using var app = await SpreadsheetTestApp.CreateAsync();
        using var intake = app.Workbook("Items", ItemHeaders,
            ["PAPER", "Paper", " office ", "ea", "A4", 5m, "Active"]);

        var imported = await app.Service.ImportAsync(InventoryWorksheet.Items, intake, default);
        Assert.Equal(1, imported.Created);
        var item = await app.Database.InventoryItems.SingleAsync();
        Assert.Equal(app.Category.Id, item.CategoryId);
        Assert.Equal(app.Unit.Id, item.UnitOfMeasureId);
        Assert.False(string.IsNullOrWhiteSpace(item.StockNumber));
        var stockNumber = item.StockNumber;

        using var update = app.Workbook("Items", ItemHeaders,
            [" paper ", "A4 Paper", "OFFICE", "EA", "A4", 7m, null]);
        var updated = await app.Service.ImportAsync(InventoryWorksheet.Items, update, default);

        Assert.Equal(1, updated.Updated);
        Assert.Equal("A4 Paper", item.Name);
        Assert.Equal(stockNumber, item.StockNumber);

        var export = await app.Service.ExportAsync(
            InventoryWorksheet.Items, new("office", "active", null), default);
        using var workbook = new MemoryStream(export.Content);
        var row = Assert.Single(app.Codec.Read(workbook, "Items", ItemHeaders));
        Assert.Equal("OFFICE", row.Cells["Category Code"]);
        Assert.Equal("EA", row.Cells["Unit Code"]);
        Assert.Matches(@"^items-active-\d{2}-\d{2}-\d{4}\.xlsx$", export.FileName);
    }

    [Fact]
    public async Task ItemImport_RejectsTheWorkbookWhenAnyCategoryIsUnknown()
    {
        await using var app = await SpreadsheetTestApp.CreateAsync();
        using var intake = app.Workbook("Items", ItemHeaders,
            ["PAPER", "Paper", "OFFICE", "EA", null, 5m, "Active"],
            ["PEN", "Pen", "MISSING", "EA", null, 5m, "Active"]);

        var result = await app.Service.ImportAsync(InventoryWorksheet.Items, intake, default);

        var error = Assert.Single(result.Errors);
        Assert.Equal(3, error.RowNumber);
        Assert.Equal("Category Code", error.Column);
        Assert.Equal(0, result.Created);
        Assert.Empty(await app.Database.InventoryItems.ToListAsync());
        Assert.Empty(await app.Database.InventoryItemNumberSequences.ToListAsync());
    }

    [Fact]
    public async Task StorageLocationImport_MatchesTheLocationCodeWithinItsWarehouse()
    {
        await using var app = await SpreadsheetTestApp.CreateAsync();
        using var intake = app.Workbook("Storage Locations", LocationHeaders,
            ["main", "A1", "Main shelf", null, null],
            ["annex", "A1", "Annex shelf", null, "Active"]);

        var result = await app.Service.ImportAsync(InventoryWorksheet.StorageLocations, intake, default);
        Assert.Empty(result.Errors);
        Assert.Equal(2, result.Created);

        var export = await app.Service.ExportAsync(
            InventoryWorksheet.StorageLocations, new(null, null, "annex"), default);
        using var workbook = new MemoryStream(export.Content);
        var row = Assert.Single(app.Codec.Read(workbook, "Storage Locations", LocationHeaders));
        Assert.Equal("ANNEX", row.Cells["Warehouse Code"]);
        Assert.Equal("A1", row.Cells["Storage Location Code"]);
    }

    [Fact]
    public async Task StockImport_CreatesOpeningEntryAndLeavesAnExactExportUnchanged()
    {
        await using var app = await SpreadsheetTestApp.CreateAsync();
        var item = await app.Inventory.CreateItemAsync(new("PAPER", "Paper", app.Category.Id, app.Unit.Id, null, 0m));
        var main = await app.Inventory.CreateStorageLocationAsync(new(app.Main.Id, "A1", "Main shelf"));
        await app.Inventory.CreateStorageLocationAsync(new(app.Annex.Id, "A1", "Annex shelf"));

        using var intake = app.Workbook("Stock Management", StockHeaders,
            ["paper", "office", "ea", "main", "a1", 10.25m, 5m, "Opening count"]);

        var imported = await app.Service.ImportAsync(InventoryWorksheet.Stock, intake, default);
        Assert.Empty(imported.Errors);
        Assert.Equal(1, imported.Created);
        Assert.Equal(10.25m, (await app.Database.InventoryStockBalances.SingleAsync()).QuantityOnHand);
        var balance = await app.Database.InventoryLocationStockBalances.SingleAsync();
        Assert.Equal(main.Id, balance.StorageLocationId);
        Assert.Equal(10.25m, balance.QuantityOnHand);
        var movement = Assert.Single(await app.Inventory.GetStockTransactionsAsync(item.Id));
        Assert.Equal("Opening count", movement.Remarks);

        var export = await app.Service.ExportAsync(InventoryWorksheet.Stock, new("paper", "InStock", null), default);
        using var exportStream = new MemoryStream(export.Content);
        var row = Assert.Single(app.Codec.Read(exportStream, "Stock Management", StockHeaders));
        Assert.Equal("MAIN", row.Cells["Warehouse Code"]);
        Assert.Equal("A1", row.Cells["Storage Location Code"]);
        Assert.Equal("OFFICE", row.Cells["Category Code"]);
        Assert.Equal("EA", row.Cells["Unit Code"]);
        exportStream.Position = 0;
        var repeated = await app.Service.ImportAsync(InventoryWorksheet.Stock, exportStream, default);
        Assert.Equal(1, repeated.Unchanged);

        using var overwrite = app.Workbook("Stock Management", StockHeaders,
            ["PAPER", "OFFICE", "EA", "MAIN", "A1", 20m, 5m, null]);
        var rejected = await app.Service.ImportAsync(InventoryWorksheet.Stock, overwrite, default);
        Assert.Equal("Quantity On Hand", Assert.Single(rejected.Errors).Column);
        Assert.Single(await app.Database.InventoryStockTransactions.ToListAsync());
    }

    private sealed record SpreadsheetTestApp(
        InventoryDbContext Database,
        InventoryService Inventory,
        InventorySpreadsheetService Service,
        ClosedXmlInventorySpreadsheetCodec Codec,
        InventoryCategory Category,
        UnitOfMeasure Unit,
        Warehouse Main,
        Warehouse Annex) : IAsyncDisposable
    {
        public static async Task<SpreadsheetTestApp> CreateAsync()
        {
            var db = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            var access = InventoryAccessTestData.Provider();
            var inventory = new InventoryService(new InventoryRepository(db), new UnusedItemLookup(), access);
            var codec = new ClosedXmlInventorySpreadsheetCodec();
            var service = new InventorySpreadsheetService(inventory, codec, new TestSpreadsheetData(db), access);
            var category = await inventory.CreateCategoryAsync(new("OFFICE", "Office", null));
            var unit = await inventory.CreateUnitOfMeasureAsync(new("EA", "Each"));
            var main = await inventory.CreateWarehouseAsync(new("MAIN", "Main"));
            var annex = await inventory.CreateWarehouseAsync(new("ANNEX", "Annex"));
            return new(db, inventory, service, codec, category, unit, main, annex);
        }

        public MemoryStream Workbook(string sheet, string[] headers, params object?[][] rows) =>
            new(Codec.Write(sheet, headers, rows));

        public ValueTask DisposeAsync() => Database.DisposeAsync();
    }

    private sealed class TestSpreadsheetData(InventoryDbContext db) : IInventorySpreadsheetData
    {
        public async Task<IReadOnlyList<InventoryLocationStockBalance>> GetLocationBalancesAsync(CancellationToken token) =>
            await db.InventoryLocationStockBalances.AsNoTracking().ToListAsync(token);

        public Task<InventorySpreadsheetImportResult> ImportInTransactionAsync(
            Func<Task<InventorySpreadsheetImportResult>> import, CancellationToken token) => import();
    }

    private sealed class UnusedItemLookup : IInventoryItemUsageLookup
    {
        public Task<bool> IsItemOnOpenRequisitionAsync(Guid id, CancellationToken token = default) =>
            Task.FromResult(false);

        public Task<bool> IsItemReferencedByHistoryAsync(Guid id, CancellationToken token = default) =>
            Task.FromResult(false);
    }
}
