using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Planning.Application.Contracts;
using Planning.Application.DTOs.FiscalYears;
using Planning.Application.Services.FiscalYears;
using Planning.Application.Services.Ppmps;
using Planning.Application.Services.Spreadsheets;
using Planning.Infrastructure.Persistence;
using Planning.Infrastructure.Repositories;
using Planning.Infrastructure.Spreadsheets;

namespace InventoryManagement.UnitTests.Planning;

public class PlanningSpreadsheetTests
{
    private static readonly PlanningWorkbookSheet Years = new("Fiscal Years",
        ["Fiscal Year Code", "Name", "Start Date", "End Date", "Status"], []);
    private static readonly PlanningWorkbookSheet Plans = new("PPMPs",
        ["Fiscal Year Code", "Department Code", "PPMP Code", "Description"], ["Status", "Approval History"]);
    private static readonly PlanningWorkbookSheet Items = new("PPMP Items",
        ["Fiscal Year Code", "Department Code", "PPMP Code", "Inventory Item Code", "Planned Quantity", "Estimated Unit Cost"],
        ["Approved Quantity", "Approved Unit Cost"]);

    [Fact]
    public async Task FiscalYears_RoundTripClosedYearAndRejectAnOverlappingWorkbook()
    {
        await using var app = new TestApp();
        using var upload = new MemoryStream(app.Codec.Write((Years,
            new object?[][] { [" fy-2026 ", "Fiscal Year 2026", "2026-01-01", "2026-12-31", "Closed"] })));

        var result = await app.FiscalYears.ImportAsync(upload, default);
        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Created);
        var export = await app.FiscalYears.ExportAsync("2026", "closed", default);
        Assert.Matches(@"^fiscal-years-closed-\d{2}-\d{2}-\d{4}\.xlsx$", export.FileName);
        using var roundTrip = new MemoryStream(export.Content);
        var unchanged = await app.FiscalYears.ImportAsync(roundTrip, default);
        Assert.Equal(1, unchanged.Unchanged);

        using var invalid = new MemoryStream(app.Codec.Write((Years, new object?[][]
        {
            ["FY-2027", "Fiscal Year 2027", "2027-01-01", "2027-12-31", "Open"],
            ["FY-2028", "Fiscal Year 2028", "2026-12-31", "2028-12-31", "Open"]
        })));
        var rejected = await app.FiscalYears.ImportAsync(invalid, default);
        Assert.Equal(0, rejected.Created);
        Assert.Contains(rejected.Errors, error => error.RowNumber == 3 && error.Column == "Start Date");
        Assert.Single(await app.Database.FiscalYears.ToListAsync());
    }

    [Fact]
    public async Task PpmpImport_UpdatesByItemCodeAndPreservesOmittedLines()
    {
        await using var app = new TestApp();
        await app.AddYearAsync();
        using var upload = app.PpmpWorkbook(
            [["fy-2026", "office", "ppmp-1", "Supplies"]],
            [["FY-2026", "OFFICE", "PPMP-1", "item-a", 2m, 3m],
             ["FY-2026", "OFFICE", "PPMP-1", "ITEM-B", 1m, 4m]]);

        var imported = await app.Ppmps.ImportAsync(upload, default);
        Assert.Empty(imported.Errors);
        Assert.Equal(1, imported.Created);
        var plan = Assert.Single(await app.Service.GetAllAsync(new()));
        Assert.Equal("Draft", plan.Status);
        Assert.Equal(app.Access.Current.EmployeeId, plan.CreatedByEmployeeId);
        Assert.Equal(10m, plan.TotalEstimatedBudget);

        using var update = app.PpmpWorkbook(
            [["FY-2026", "OFFICE", "PPMP-1", "Supplies"]],
            [["FY-2026", "OFFICE", "PPMP-1", "ITEM-A", 3m, 3m]]);
        var updated = await app.Ppmps.ImportAsync(update, default);
        Assert.Equal(1, updated.Updated);
        var saved = await app.Service.GetByIdAsync(plan.Id);
        Assert.NotNull(saved);
        Assert.Equal(2, saved.Items.Count);
        Assert.Equal(13m, saved.TotalEstimatedBudget);
        Assert.Contains(saved.ApprovalHistory, entry => entry.Action == "ItemUpdated");

        var export = await app.Ppmps.ExportAsync(new(Status: "Draft"), default);
        using var roundTrip = new MemoryStream(export.Content);
        var repeated = await app.Ppmps.ImportAsync(roundTrip, default);
        Assert.Empty(repeated.Errors);
        Assert.Equal(1, repeated.Unchanged);
    }

    [Fact]
    public async Task PpmpImport_ReportsWorksheetErrorsAndGlobalReadDoesNotGrantWrites()
    {
        await using var app = new TestApp();
        await app.AddYearAsync();
        app.Access.Current = NewAccess(app.Office.Id, AccessPermissions.DataGlobalRead);
        using var upload = app.PpmpWorkbook(
            [["FY-2026", "OFFICE", "PPMP-1", null], ["FY-2026", "OTHER", "PPMP-2", null]],
            [["FY-2026", "OFFICE", "PPMP-1", "MISSING", 2m, 3m]]);

        var result = await app.Ppmps.ImportAsync(upload, default);

        Assert.Equal(0, result.Created);
        Assert.Contains(result.Errors, error => error.Sheet == Plans.Name && error.Column == "Department Code");
        Assert.Contains(result.Errors, error => error.Sheet == Items.Name && error.Column == "Inventory Item Code");
        Assert.Empty(await app.Database.Ppmps.ToListAsync());
    }

    [Fact]
    public async Task ApprovedPpmp_ExportsApprovedValuesAndRejectsItemEdits()
    {
        await using var app = new TestApp();
        var year = await app.AddYearAsync();
        var plan = await app.Service.CreateAsync(new(year.Id, app.Office.Id, "PPMP-1", null));
        var item = Assert.Single((await app.Adapters.GetByCodesAsync(["ITEM-A"])).Values);
        await app.Service.AddItemAsync(plan.Id, new(item.Id, 2m, 3m));
        await app.Service.SubmitAsync(plan.Id);
        await app.Service.ApproveAsync(plan.Id);

        var export = await app.Ppmps.ExportOneAsync(plan.Id, default);
        Assert.NotNull(export);
        using var content = new MemoryStream(export.Content);
        var sheets = app.Codec.Read(content, Plans, Items);
        var row = Assert.Single(sheets[Items.Name]);
        Assert.Equal("2", row.Values["Approved Quantity"]);
        Assert.Contains("Approved", Assert.Single(sheets[Plans.Name]).Values["Approval History"]);

        using var upload = app.PpmpWorkbook(
            [["FY-2026", "OFFICE", "PPMP-1", null]],
            [["FY-2026", "OFFICE", "PPMP-1", "ITEM-A", 8m, 3m]]);
        var rejected = await app.Ppmps.ImportAsync(upload, default);
        Assert.Equal(Items.Name, Assert.Single(rejected.Errors).Sheet);
        Assert.Equal(2m, (await app.Database.PpmpItems.SingleAsync()).PlannedQuantity);

        await app.Service.ReturnForRevisionAsync(plan.Id);
        using var revision = app.PpmpWorkbook(
            [["FY-2026", "OFFICE", "PPMP-1", null]],
            [["FY-2026", "OFFICE", "PPMP-1", "ITEM-A", 8m, 3m]]);
        var revised = await app.Ppmps.ImportAsync(revision, default);
        Assert.Empty(revised.Errors);
        Assert.Equal(1, revised.Updated);
        var saved = await app.Database.PpmpItems.SingleAsync();
        Assert.Equal(8m, saved.PlannedQuantity);
        Assert.Equal(2m, saved.ApprovedQuantity);

        app.Access.Current = NewAccess(app.Other.Id);
        Assert.Null(await app.Ppmps.ExportOneAsync(plan.Id, default));
        var listExport = await app.Ppmps.ExportAsync(new(), default);
        using var listContent = new MemoryStream(listExport.Content);
        Assert.Empty(app.Codec.Read(listContent, Plans, Items)[Plans.Name]);
    }

    private static AccessContext NewAccess(Guid departmentId, params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), departmentId, permissions);

    private sealed class TestApp : IAsyncDisposable
    {
        private readonly FiscalYearService _fiscalYearService;
        public PlanningDbContext Database { get; } = new(new DbContextOptionsBuilder<PlanningDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        public PlanningDepartmentInfo Office { get; } = new(Guid.NewGuid(), "OFFICE", "Office", true);
        public PlanningDepartmentInfo Other { get; } = new(Guid.NewGuid(), "OTHER", "Other department", true);
        public ClosedXmlPlanningWorkbook Codec { get; } = new();
        public MutableAccess Access { get; }
        public TestLookups Adapters { get; }
        public PpmpService Service { get; }
        public FiscalYearSpreadsheetService FiscalYears { get; }
        public PpmpSpreadsheetService Ppmps { get; }

        public TestApp()
        {
            var years = new FiscalYearRepository(Database);
            var transaction = new InMemoryWorkbookTransaction();
            _fiscalYearService = new FiscalYearService(years);
            Access = new(NewAccess(Office.Id));
            Adapters = new(Office, Other);
            Service = new(new PpmpRepository(Database), years, Adapters, Adapters, Adapters, Adapters,
                new FakePpmpApprovalAccessProvider(), Access);
            FiscalYears = new(_fiscalYearService, Codec, transaction);
            Ppmps = new(Service, _fiscalYearService, Adapters, Adapters, Access, Codec, transaction);
        }

        public Task<FiscalYearResponse> AddYearAsync() =>
            _fiscalYearService.CreateAsync(new("FY-2026", "Fiscal Year 2026", new(2026, 1, 1), new(2026, 12, 31)));

        public MemoryStream PpmpWorkbook(object?[][] plans, object?[][] items) =>
            new(Codec.Write((Plans, plans), (Items, items)));

        public ValueTask DisposeAsync() => Database.DisposeAsync();
    }

    private sealed class InMemoryWorkbookTransaction : IPlanningWorkbookTransaction
    {
        public Task<PlanningImportResult> ImportAsync(
            Func<Task<PlanningImportResult>> import, CancellationToken cancellationToken) => import();
    }

    private sealed class MutableAccess(AccessContext access) : IAccessContextProvider
    {
        public AccessContext Current { get; set; } = access;
        public Task<AccessContext?> GetAsync(CancellationToken token = default) =>
            Task.FromResult<AccessContext?>(Current);
    }

    private sealed class TestLookups(PlanningDepartmentInfo office, PlanningDepartmentInfo other)
        : IPlanningDepartmentLookup, IPlanningInventoryLookup, IPlanningInventoryCodeLookup,
          IPlanningEmployeeLookup, IPpmpUsageProvider
    {
        private readonly PlanningInventoryItemInfo[] _items =
        [
            new(Guid.NewGuid(), "ITEM-A", "Item A", true, Guid.NewGuid(), "EA", "Each", true),
            new(Guid.NewGuid(), "ITEM-B", "Item B", true, Guid.NewGuid(), "EA", "Each", true)
        ];

        Task<PlanningDepartmentInfo?> IPlanningDepartmentLookup.GetByIdAsync(Guid id, CancellationToken token) =>
            Task.FromResult<PlanningDepartmentInfo?>(id == office.Id ? office : id == other.Id ? other : null);

        public Task<PlanningInventoryItemInfo?> GetByIdAsync(Guid id, CancellationToken token) =>
            Task.FromResult(_items.SingleOrDefault(item => item.Id == id));

        public Task<IReadOnlyDictionary<Guid, PlanningInventoryItemInfo>> GetByIdsAsync(
            IReadOnlyCollection<Guid> ids, CancellationToken token) =>
            Task.FromResult<IReadOnlyDictionary<Guid, PlanningInventoryItemInfo>>(
                _items.Where(item => ids.Contains(item.Id)).ToDictionary(item => item.Id));

        public Task<IReadOnlyDictionary<string, PlanningInventoryItemInfo>> GetByCodesAsync(
            IReadOnlyCollection<string> codes, CancellationToken token = default) =>
            Task.FromResult<IReadOnlyDictionary<string, PlanningInventoryItemInfo>>(
                _items.Where(item => codes.Contains(item.ItemCode, StringComparer.OrdinalIgnoreCase))
                    .ToDictionary(item => item.ItemCode, StringComparer.OrdinalIgnoreCase));

        Task<IReadOnlyDictionary<Guid, PlanningEmployeeInfo>> IPlanningEmployeeLookup.GetByIdsAsync(
            IReadOnlyCollection<Guid> ids, CancellationToken token) =>
            Task.FromResult<IReadOnlyDictionary<Guid, PlanningEmployeeInfo>>(new Dictionary<Guid, PlanningEmployeeInfo>());

        public Task<IReadOnlyDictionary<Guid, PpmpItemUsageInfo>> GetUsageAsync(
            IReadOnlyCollection<Guid> ids, CancellationToken token) =>
            Task.FromResult<IReadOnlyDictionary<Guid, PpmpItemUsageInfo>>(new Dictionary<Guid, PpmpItemUsageInfo>());
    }
}
