using Delivery.Infrastructure.Persistence;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Reporting.Application.DTOs;
using Reporting.Domain.Entities;
using Reporting.Infrastructure.Persistence.Repositories;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Reporting;

/// <summary>
/// Focused tests for the monthly RSMI calculation. The report is calculated
/// from persisted issuance, return, and correction documents, so the tests
/// use the real reporting repository over in-memory module databases.
/// </summary>
public class MonthlyRsmiReportTests
{
    private const string EntityName = "Department of Example";
    private const string FundCluster = "01";

    [Fact]
    public async Task Report_FiltersByReportingMonth()
    {
        await using var harness = CreateHarness();

        var itemId = await harness.AddInventoryItemAsync("000001", "Bond Paper", "Ream");
        var requisitionId = await harness.AddRequisitionAsync();
        await harness.IssueAsync(requisitionId, itemId, 5m);

        var currentMonth = await harness.GetReportAsync(
            DateTime.UtcNow.Year,
            DateTime.UtcNow.Month);

        var line = Assert.Single(currentMonth.Lines);
        Assert.Equal(5m, line.QuantityIssued);

        var nextMonth = DateTime.UtcNow.AddMonths(1);

        var otherMonth = await harness.GetReportAsync(
            nextMonth.Year,
            nextMonth.Month);

        Assert.Empty(otherMonth.Lines);
        Assert.Equal(0m, otherMonth.TotalQuantityIssued);
    }

    [Fact]
    public async Task Report_GroupsMultipleIssuanceDocumentsUnderOneRis()
    {
        await using var harness = CreateHarness();

        var itemId = await harness.AddInventoryItemAsync("000001", "Bond Paper", "Ream");
        var requisitionId = await harness.AddRequisitionAsync();

        var first = await harness.IssueAsync(requisitionId, itemId, 3m);
        var second = await harness.IssueAsync(requisitionId, itemId, 4m);

        var report = await harness.GetCurrentMonthReportAsync();

        var line = Assert.Single(report.Lines);
        Assert.Equal(7m, line.QuantityIssued);
        Assert.Equal(harness.RequisitionNumber, line.RisNumber);
        Assert.Contains(first.IssuanceNumber, line.ReferenceNumber);
        Assert.Contains(second.IssuanceNumber, line.ReferenceNumber);
        Assert.Single(report.Lines);
    }

    [Fact]
    public async Task Report_AccumulatesPartialAndRepeatedIssuance()
    {
        await using var harness = CreateHarness();

        var itemId = await harness.AddInventoryItemAsync("000002", "Pencil", "Piece");
        var requisitionId = await harness.AddRequisitionAsync();

        await harness.IssueAsync(requisitionId, itemId, 2m);
        await harness.IssueAsync(requisitionId, itemId, 3m);

        var report = await harness.GetCurrentMonthReportAsync();

        var line = Assert.Single(report.Lines);
        Assert.Equal(5m, line.QuantityIssued);
    }

    [Fact]
    public async Task Report_SubtractsReturnsFromOriginalIssuance()
    {
        await using var harness = CreateHarness();

        var itemId = await harness.AddInventoryItemAsync("000003", "Folder", "Piece");
        var requisitionId = await harness.AddRequisitionAsync();

        var issuance = await harness.IssueAsync(requisitionId, itemId, 5m);

        await harness.ReturnAsync(issuance, 2m);

        var report = await harness.GetCurrentMonthReportAsync();

        var line = Assert.Single(report.Lines);
        Assert.Equal(3m, line.QuantityIssued);

        // The original issuance document is preserved.
        var issuanceItems = await harness.RequisitionsDb
            .RequisitionIssuanceItems
            .AsNoTracking()
            .SingleAsync(item => item.Id == issuance.IssuanceItemId);
        Assert.Equal(5m, issuanceItems.QuantityIssued);
    }

    [Fact]
    public async Task Report_UsesCorrectedQuantityWhenCorrectionRestoresStock()
    {
        await using var harness = CreateHarness();

        var itemId = await harness.AddInventoryItemAsync("000004", "Eraser", "Piece");
        var requisitionId = await harness.AddRequisitionAsync();

        var issuance = await harness.IssueAsync(requisitionId, itemId, 5m);

        await harness.CorrectAsync(issuance, originalQuantity: 5m, correctedQuantity: 3m);

        var report = await harness.GetCurrentMonthReportAsync();

        var line = Assert.Single(report.Lines);
        Assert.Equal(3m, line.QuantityIssued);
    }

    [Fact]
    public async Task Report_UsesCorrectedQuantityWhenCorrectionDeductsMoreStock()
    {
        await using var harness = CreateHarness();

        var itemId = await harness.AddInventoryItemAsync("000005", "Stapler", "Piece");
        var requisitionId = await harness.AddRequisitionAsync();

        var issuance = await harness.IssueAsync(requisitionId, itemId, 5m);

        await harness.CorrectAsync(issuance, originalQuantity: 5m, correctedQuantity: 7m);

        var report = await harness.GetCurrentMonthReportAsync();

        var line = Assert.Single(report.Lines);
        Assert.Equal(7m, line.QuantityIssued);
    }

    [Fact]
    public async Task Report_AlwaysReportsZeroUnitCostAndAmount()
    {
        await using var harness = CreateHarness();

        var itemId = await harness.AddInventoryItemAsync("000006", "Marker", "Piece");
        var requisitionId = await harness.AddRequisitionAsync();
        await harness.IssueAsync(requisitionId, itemId, 4m);

        var report = await harness.GetCurrentMonthReportAsync();

        var line = Assert.Single(report.Lines);
        Assert.Equal(0m, line.UnitCost);
        Assert.Equal(0m, line.Amount);
    }

    [Fact]
    public async Task Report_IncludesRsmiHeaderAndItemDetails()
    {
        await using var harness = CreateHarness();

        var itemId = await harness.AddInventoryItemAsync(
            "000007", "Ballpen", "Box");

        var requisitionId = await harness.AddRequisitionAsync();
        await harness.IssueAsync(requisitionId, itemId, 2m);

        var report = await harness.GetCurrentMonthReportAsync();

        var line = Assert.Single(report.Lines);

        Assert.Equal(EntityName, report.EntityName);
        Assert.Equal(FundCluster, report.FundCluster);
        Assert.Equal(DateTime.UtcNow.Year, report.ReportingYear);
        Assert.Equal(DateTime.UtcNow.Month, report.ReportingMonth);
        Assert.Equal(
            new DateTime(
                report.ReportingYear,
                report.ReportingMonth,
                1,
                0,
                0,
                0,
                DateTimeKind.Utc),
            report.ReportingPeriodStartUtc);
        Assert.Equal(
            report.ReportingPeriodStartUtc.AddMonths(1),
            report.ReportingPeriodEndUtc);
        Assert.Matches(
            $@"^RSMI-{report.ReportingYear:0000}{report.ReportingMonth:00}$",
            report.ReportNumber);
        Assert.NotEqual(default, report.ReportDateUtc);
        Assert.Equal(2m, report.TotalQuantityIssued);

        Assert.Equal(harness.DepartmentCode, line.ResponsibilityCenterCode);
        Assert.Equal("000007", line.StockNumber);
        Assert.Equal("Ballpen", line.ItemDescription);
        Assert.Equal("Box", line.UnitOfMeasure);
        Assert.Equal(harness.RequisitionNumber, line.RisNumber);
    }

    [Fact]
    public async Task Report_ReturnsEmptyResultForPeriodWithoutIssuance()
    {
        await using var harness = CreateHarness();

        var nextMonth = DateTime.UtcNow.AddMonths(1);

        var report = await harness.GetReportAsync(
            nextMonth.Year,
            nextMonth.Month);

        Assert.Empty(report.Lines);
        Assert.Equal(0m, report.TotalQuantityIssued);
        Assert.Equal(
            new DateTime(
                nextMonth.Year,
                nextMonth.Month,
                1,
                0,
                0,
                0,
                DateTimeKind.Utc),
            report.ReportingPeriodStartUtc);
    }

    [Theory]
    [InlineData(2026, 0)]
    [InlineData(2026, 13)]
    [InlineData(0, 1)]
    public async Task Report_RejectsInvalidReportingPeriod(int year, int month)
    {
        await using var harness = CreateHarness();

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => harness.GetReportAsync(year, month));

        Assert.Contains("reporting", exception.Message);
    }

    [Fact]
    public async Task Report_NeverCountsCorrectionMovementsAsSeparateIssuanceDocuments()
    {
        await using var harness = CreateHarness();

        var itemId = await harness.AddInventoryItemAsync("000008", "Paper Clip", "Box");
        var requisitionId = await harness.AddRequisitionAsync();

        var issuance = await harness.IssueAsync(requisitionId, itemId, 5m);

        await harness.CorrectAsync(issuance, originalQuantity: 5m, correctedQuantity: 4m);

        var report = await harness.GetCurrentMonthReportAsync();

        var line = Assert.Single(report.Lines);
        Assert.Equal(issuance.IssuanceNumber, line.ReferenceNumber);
        Assert.Equal(4m, line.QuantityIssued);
    }

    private static RsmiReportHarness CreateHarness()
    {
        return RsmiReportHarness.Create();
    }

    private sealed class RsmiReportHarness : IAsyncDisposable
    {
        private readonly OrganizationDbContext _organizationDb;
        private readonly DeliveryDbContext _deliveryDb;
        private readonly Guid _departmentId;
        private int _requisitionSequence;
        private int _issuanceSequence;
        private int _returnSequence;
        private int _correctionSequence;

        private RsmiReportHarness(
            RequisitionsDbContext requisitionsDb,
            InventoryDbContext inventoryDb,
            OrganizationDbContext organizationDb,
            DeliveryDbContext deliveryDb,
            Guid departmentId,
            string departmentCode,
            string requisitionNumber)
        {
            RequisitionsDb = requisitionsDb;
            InventoryDb = inventoryDb;
            _organizationDb = organizationDb;
            _deliveryDb = deliveryDb;
            _departmentId = departmentId;
            DepartmentCode = departmentCode;
            RequisitionNumber = requisitionNumber;
        }

        public RequisitionsDbContext RequisitionsDb { get; }

        public InventoryDbContext InventoryDb { get; }

        public string DepartmentCode { get; }

        public string RequisitionNumber { get; private set; }

        public static RsmiReportHarness Create()
        {
            var suffix = Guid.NewGuid().ToString("N");

            var requisitionsDb = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseInMemoryDatabase($"rsmi-requisitions-{suffix}")
                    .Options);

            var inventoryDb = new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseInMemoryDatabase($"rsmi-inventory-{suffix}")
                    .Options);

            var organizationDb = new OrganizationDbContext(
                new DbContextOptionsBuilder<OrganizationDbContext>()
                    .UseInMemoryDatabase($"rsmi-organization-{suffix}")
                    .Options);

            var deliveryDb = new DeliveryDbContext(
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseInMemoryDatabase($"rsmi-delivery-{suffix}")
                    .Options);

            var department = new Department("RC-001", "Administration");

            organizationDb.Departments.Add(department);
            organizationDb.SaveChanges();

            return new RsmiReportHarness(
                requisitionsDb,
                inventoryDb,
                organizationDb,
                deliveryDb,
                department.Id,
                department.Code,
                "CS-26-12-001");
        }

        public async Task<Guid> AddInventoryItemAsync(
            string stockNumber,
            string name,
            string unitOfMeasureName)
        {
            var unit = new UnitOfMeasure(
                unitOfMeasureName.ToUpperInvariant()[..2],
                unitOfMeasureName);

            var categoryId = Guid.NewGuid();

            var item = new InventoryItem(
                $"ITEM-{stockNumber}",
                stockNumber,
                name,
                categoryId,
                unit.Id);

            InventoryDb.UnitsOfMeasure.Add(unit);
            InventoryDb.InventoryItems.Add(item);

            await InventoryDb.SaveChangesAsync();

            return item.Id;
        }

        public async Task<Guid> AddRequisitionAsync()
        {
            var requisition = new Requisition(
                Guid.NewGuid(),
                _departmentId,
                Guid.NewGuid(),
                "Office supplies");

            _requisitionSequence++;

            requisition.AssignRequisitionNumber(
                $"CS-26-12-{_requisitionSequence:000}");

            RequisitionsDb.Requisitions.Add(requisition);

            await RequisitionsDb.SaveChangesAsync();

            RequisitionNumber = requisition.RequisitionNumber;

            return requisition.Id;
        }

        public async Task<IssuanceResult> IssueAsync(
            Guid requisitionId,
            Guid inventoryItemId,
            decimal quantity)
        {
            _issuanceSequence++;

            var issuance = new RequisitionIssuance(
                $"ISS-202612-{_issuanceSequence:0000}",
                requisitionId,
                Guid.NewGuid(),
                Guid.NewGuid());

            var item = new RequisitionIssuanceItem(
                issuance.Id,
                Guid.NewGuid(),
                inventoryItemId,
                Guid.NewGuid(),
                quantity);

            issuance.AddItem(item);
            issuance.MarkIssued();

            RequisitionsDb.RequisitionIssuances.Add(issuance);

            await RequisitionsDb.SaveChangesAsync();

            return new IssuanceResult(
                issuance.Id,
                item.Id,
                issuance.IssuanceNumber);
        }

        public async Task ReturnAsync(
            IssuanceResult issuance,
            decimal quantity)
        {
            _returnSequence++;

            var returnDocument = new RequisitionIssuanceReturn(
                $"RTR-202612-{_returnSequence:0000}",
                await GetRequisitionIdAsync(issuance.IssuanceId),
                issuance.IssuanceId,
                Guid.NewGuid(),
                Guid.NewGuid());

            returnDocument.AddItem(new RequisitionIssuanceReturnItem(
                returnDocument.Id,
                issuance.IssuanceItemId,
                Guid.NewGuid(),
                quantity));

            RequisitionsDb.RequisitionIssuanceReturns.Add(returnDocument);

            await RequisitionsDb.SaveChangesAsync();
        }

        public async Task CorrectAsync(
            IssuanceResult issuance,
            decimal originalQuantity,
            decimal correctedQuantity)
        {
            _correctionSequence++;

            var correction = new RequisitionIssuanceCorrection(
                $"COR-202612-{_correctionSequence:0000}",
                await GetRequisitionIdAsync(issuance.IssuanceId),
                issuance.IssuanceId,
                Guid.NewGuid(),
                Guid.NewGuid());

            correction.AddItem(new RequisitionIssuanceCorrectionItem(
                correction.Id,
                issuance.IssuanceItemId,
                originalQuantity,
                correctedQuantity));

            RequisitionsDb.RequisitionIssuanceCorrections.Add(correction);

            await RequisitionsDb.SaveChangesAsync();
        }

        public Task<MonthlyRsmiReport> GetCurrentMonthReportAsync()
        {
            return GetReportAsync(
                DateTime.UtcNow.Year,
                DateTime.UtcNow.Month);
        }

        public Task<MonthlyRsmiReport> GetReportAsync(int year, int month)
        {
            var repository = new ReportingRepository(
                InventoryDb,
                RequisitionsDb,
                _deliveryDb,
                _organizationDb);

            return repository.GetMonthlyRsmiReportAsync(
                new MonthlyRsmiReportRequest
                {
                    Year = year,
                    Month = month,
                    EntityName = EntityName,
                    FundCluster = FundCluster
                });
        }

        private async Task<Guid> GetRequisitionIdAsync(Guid issuanceId)
        {
            var issuance = await RequisitionsDb.RequisitionIssuances
                .AsNoTracking()
                .SingleAsync(document => document.Id == issuanceId);

            return issuance.RequisitionId;
        }

        public async ValueTask DisposeAsync()
        {
            await RequisitionsDb.DisposeAsync();
            await InventoryDb.DisposeAsync();
            await _organizationDb.DisposeAsync();
            await _deliveryDb.DisposeAsync();
        }
    }

    private sealed record IssuanceResult(
        Guid IssuanceId,
        Guid IssuanceItemId,
        string IssuanceNumber);
}
