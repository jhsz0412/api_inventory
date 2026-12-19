using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.FulfillmentTests;

/// <summary>
/// Verifies the dashboard inventory projection in the API host. Global and
/// operational scopes see shared inventory metrics and all recent activity.
/// A requesting department receives the same aggregate metrics but only its
/// own requisition activity and stock movements linked to its own documents.
/// </summary>
public class FulfillmentDashboardInventorySourceTests
{
    [Fact]
    public async Task GlobalScope_ReturnsMetricsAndAllRecentActivityWithLinks()
    {
        await using var app = await TestApp.CreateAsync();

        var response = await app.Source.GetAsync(requestingDepartmentId: null);

        Assert.Equal(3, response.TotalItems);
        Assert.Equal(2, response.TotalStockBalances);
        Assert.Equal(1, response.LowStockItems);
        Assert.Equal(1, response.OutOfStockItems);
        Assert.Equal(23m, response.TotalQuantityOnHand);

        Assert.Equal(3, response.RecentRequisitions.Count);
        Assert.Contains(response.RecentRequisitions, row =>
            row.RequisitionId == app.DepartmentBRequisitionId &&
            row.RequisitionNumber == "CS-26-12-003" &&
            row.DepartmentName == "Engineering");

        Assert.Equal(4, response.RecentStockMovements.Count);

        var issuanceMovement = Assert.Single(
            response.RecentStockMovements,
            movement => movement.ReferenceNumber == "ISS-202612-0001");
        Assert.Equal(app.DepartmentARequisitionId, issuanceMovement.RequisitionId);
        Assert.Equal("CS-26-12-001", issuanceMovement.RequisitionNumber);
        Assert.Equal("ITEM-001", issuanceMovement.ItemCode);
        Assert.Equal("Ballpen", issuanceMovement.ItemName);
        Assert.Equal("StockOut", issuanceMovement.TransactionType);
        Assert.Equal("A-01", issuanceMovement.StorageLocationCode);
        Assert.Equal("Aisle 1", issuanceMovement.StorageLocationName);

        var returnMovement = Assert.Single(
            response.RecentStockMovements,
            movement => movement.ReferenceNumber == "RTR-202612-0001-0");
        Assert.Equal(
            app.DepartmentAReturnRequisitionId,
            returnMovement.RequisitionId);
        Assert.Equal("CS-26-12-002", returnMovement.RequisitionNumber);
        Assert.Equal("StockIn", returnMovement.TransactionType);

        var otherDepartmentMovement = Assert.Single(
            response.RecentStockMovements,
            movement => movement.ReferenceNumber == "ISS-202612-0002");
        Assert.Equal(
            app.DepartmentBRequisitionId,
            otherDepartmentMovement.RequisitionId);

        var unlinkedMovement = Assert.Single(
            response.RecentStockMovements,
            movement => movement.ReferenceNumber == "RECEIPT-001");
        Assert.Null(unlinkedMovement.RequisitionId);
        Assert.Null(unlinkedMovement.RequisitionNumber);
    }

    [Fact]
    public async Task RequestingDepartmentScope_ReturnsOnlyOwnRequisitionsAndMovements()
    {
        await using var app = await TestApp.CreateAsync();

        var response = await app.Source.GetAsync(app.DepartmentAId);

        // Shared inventory metrics are identical for requesting departments.
        Assert.Equal(3, response.TotalItems);
        Assert.Equal(2, response.TotalStockBalances);
        Assert.Equal(1, response.LowStockItems);
        Assert.Equal(1, response.OutOfStockItems);
        Assert.Equal(23m, response.TotalQuantityOnHand);

        Assert.Equal(2, response.RecentRequisitions.Count);
        Assert.All(response.RecentRequisitions, row =>
            Assert.Equal("Accounting", row.DepartmentName));
        Assert.DoesNotContain(
            response.RecentRequisitions,
            row => row.RequisitionId == app.DepartmentBRequisitionId);

        Assert.Equal(2, response.RecentStockMovements.Count);
        Assert.All(response.RecentStockMovements, movement =>
        {
            Assert.NotNull(movement.RequisitionId);
            Assert.NotEqual(
                app.DepartmentBRequisitionId,
                movement.RequisitionId);
        });
        Assert.Contains(response.RecentStockMovements, movement =>
            movement.ReferenceNumber == "ISS-202612-0001" &&
            movement.RequisitionId == app.DepartmentARequisitionId);
        Assert.Contains(response.RecentStockMovements, movement =>
            movement.ReferenceNumber == "RTR-202612-0001-0" &&
            movement.RequisitionId == app.DepartmentAReturnRequisitionId);
        Assert.DoesNotContain(
            response.RecentStockMovements,
            movement => movement.ReferenceNumber == "ISS-202612-0002");
        Assert.DoesNotContain(
            response.RecentStockMovements,
            movement => movement.ReferenceNumber == "RECEIPT-001");
    }

    private sealed class TestApp : IAsyncDisposable
    {
        private readonly InventoryDbContext _inventory;
        private readonly RequisitionsDbContext _requisitions;
        private readonly OrganizationDbContext _organization;

        private TestApp(
            InventoryDbContext inventory,
            RequisitionsDbContext requisitions,
            OrganizationDbContext organization)
        {
            _inventory = inventory;
            _requisitions = requisitions;
            _organization = organization;
            Source = new FulfillmentDashboardInventorySource(
                inventory,
                requisitions,
                organization);
        }

        public FulfillmentDashboardInventorySource Source { get; }

        public Guid DepartmentAId { get; private set; }
        public Guid DepartmentBRequisitionId { get; private set; }
        public Guid DepartmentARequisitionId { get; private set; }
        public Guid DepartmentAReturnRequisitionId { get; private set; }

        public static async Task<TestApp> CreateAsync()
        {
            var inventory = new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseInMemoryDatabase($"dashboard-inventory-{Guid.NewGuid():N}")
                    .Options);
            var requisitions = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseInMemoryDatabase($"dashboard-requisitions-{Guid.NewGuid():N}")
                    .Options);
            var organization = new OrganizationDbContext(
                new DbContextOptionsBuilder<OrganizationDbContext>()
                    .UseInMemoryDatabase($"dashboard-organization-{Guid.NewGuid():N}")
                    .Options);

            var app = new TestApp(inventory, requisitions, organization);

            var departmentA = new Department("ACC", "Accounting");
            var departmentB = new Department("ENG", "Engineering");
            organization.Departments.AddRange(departmentA, departmentB);
            app.DepartmentAId = departmentA.Id;
            await organization.SaveChangesAsync();

            var fiscalYearId = Guid.NewGuid();
            var requesterId = Guid.NewGuid();
            var requisitionA = CreateRequisition(
                "CS-26-12-001",
                departmentA.Id,
                fiscalYearId,
                requesterId,
                "Office supplies for Accounting");
            var requisitionAReturn = CreateRequisition(
                "CS-26-12-002",
                departmentA.Id,
                fiscalYearId,
                requesterId,
                "Returned stock from Accounting");
            var requisitionB = CreateRequisition(
                "CS-26-12-003",
                departmentB.Id,
                fiscalYearId,
                Guid.NewGuid(),
                "Engineering consumables");

            app.DepartmentARequisitionId = requisitionA.Id;
            app.DepartmentAReturnRequisitionId = requisitionAReturn.Id;
            app.DepartmentBRequisitionId = requisitionB.Id;

            requisitions.Requisitions.AddRange(
                requisitionA,
                requisitionAReturn,
                requisitionB);

            var issuedBy = Guid.NewGuid();
            var issuanceA = new RequisitionIssuance(
                "ISS-202612-0001",
                requisitionA.Id,
                issuedBy,
                Guid.NewGuid());
            var issuanceB = new RequisitionIssuance(
                "ISS-202612-0002",
                requisitionB.Id,
                issuedBy,
                Guid.NewGuid());
            var returnDocument = new RequisitionIssuanceReturn(
                "RTR-202612-0001",
                requisitionAReturn.Id,
                issuanceA.Id,
                Guid.NewGuid(),
                issuedBy);

            requisitions.RequisitionIssuances.AddRange(issuanceA, issuanceB);
            requisitions.RequisitionIssuanceReturns.Add(returnDocument);
            await requisitions.SaveChangesAsync();

            var category = new InventoryCategory("CAT-001", "Office Supplies");
            var unit = new UnitOfMeasure("PCS", "Pieces");
            var lowStockItem = new InventoryItem(
                "ITEM-001",
                "000001",
                "Ballpen",
                category.Id,
                unit.Id,
                reorderLevel: 5m);
            var outOfStockItem = new InventoryItem(
                "ITEM-002",
                "000002",
                "Paper",
                category.Id,
                unit.Id,
                reorderLevel: 10m);
            var healthyItem = new InventoryItem(
                "ITEM-003",
                "000003",
                "Toner",
                category.Id,
                unit.Id,
                reorderLevel: 2m);

            inventory.InventoryCategories.Add(category);
            inventory.UnitsOfMeasure.Add(unit);
            inventory.InventoryItems.AddRange(
                lowStockItem,
                outOfStockItem,
                healthyItem);

            var warehouse = new Warehouse("WH-001", "Main Warehouse");
            var location = new StorageLocation(
                warehouse.Id,
                "A-01",
                "Aisle 1");
            inventory.Warehouses.Add(warehouse);
            inventory.StorageLocations.Add(location);
            await inventory.SaveChangesAsync();

            var lowBalance = new InventoryStockBalance(lowStockItem.Id);
            lowBalance.IncreaseStock(3m);
            var healthyBalance = new InventoryStockBalance(healthyItem.Id);
            healthyBalance.IncreaseStock(20m);
            inventory.InventoryStockBalances.AddRange(lowBalance, healthyBalance);

            var stockOutA = new InventoryStockTransaction(
                lowStockItem.Id,
                InventoryStockTransactionType.StockOut,
                3m,
                6m,
                3m,
                "ISS-202612-0001",
                "Warehouse issuance ISS-202612-0001 for RIS CS-26-12-001");
            stockOutA.AssignStorageLocation(location.Id);

            var returnMovement = new InventoryStockTransaction(
                lowStockItem.Id,
                InventoryStockTransactionType.StockIn,
                1m,
                3m,
                4m,
                "RTR-202612-0001-0",
                "Return RTR-202612-0001 against ISS-202612-0001");
            returnMovement.AssignStorageLocation(location.Id);

            var stockOutB = new InventoryStockTransaction(
                lowStockItem.Id,
                InventoryStockTransactionType.StockOut,
                2m,
                20m,
                18m,
                "ISS-202612-0002",
                "Warehouse issuance ISS-202612-0002 for RIS CS-26-12-003");
            stockOutB.AssignStorageLocation(location.Id);

            var receipt = new InventoryStockTransaction(
                lowStockItem.Id,
                InventoryStockTransactionType.StockIn,
                5m,
                0m,
                5m,
                "RECEIPT-001",
                "Direct receipt");
            receipt.AssignStorageLocation(location.Id);

            inventory.InventoryStockTransactions.AddRange(
                stockOutA,
                returnMovement,
                stockOutB,
                receipt);
            await inventory.SaveChangesAsync();

            return app;
        }

        private static Requisition CreateRequisition(
            string number,
            Guid departmentId,
            Guid fiscalYearId,
            Guid requesterId,
            string purpose)
        {
            var requisition = new Requisition(
                requesterId,
                departmentId,
                fiscalYearId,
                purpose);
            requisition.AssignRequisitionNumber(number);
            requisition.AddItem(new RequisitionItem(
                requisition.Id,
                Guid.NewGuid(),
                Guid.NewGuid(),
                5m,
                10m));
            return requisition;
        }

        public async ValueTask DisposeAsync()
        {
            await _inventory.DisposeAsync();
            await _requisitions.DisposeAsync();
            await _organization.DisposeAsync();
        }
    }
}
