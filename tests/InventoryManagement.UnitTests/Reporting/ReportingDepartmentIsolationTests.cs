using BuildingBlocks.Application.Security;
using System.Reflection;
using Delivery.Domain.Entities;
using Delivery.Infrastructure.Persistence;
using DeliveryEntity = Delivery.Domain.Entities.Delivery;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using Reporting.Application.DTOs;
using Reporting.Application.Interfaces;
using Reporting.Application.Services;
using Reporting.Presentation.Controllers;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Reporting;

/// <summary>
/// Focused tests for department isolation in the Reporting module. The
/// requisition, delivery, and requisition-summary reports are department-owned;
/// the inventory stock reports and the RSMI are shared warehouse data.
/// </summary>
public class ReportingDepartmentIsolationTests
{
    [Fact]
    public async Task RequisitionReport_ExcludesOtherDepartments()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddRequisitionAsync(harness.DepartmentAId);
        await harness.AddRequisitionAsync(harness.DepartmentBId);

        var report = await harness.GetRequisitionReportAsync(
            harness.Access(harness.DepartmentAId),
            new RequisitionReportRequest());

        var line = Assert.Single(report);
        Assert.Equal(harness.DepartmentAId, line.DepartmentId);
    }

    [Fact]
    public async Task RequisitionReport_GlobalRead_ReturnsEveryDepartment()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddRequisitionAsync(harness.DepartmentAId);
        await harness.AddRequisitionAsync(harness.DepartmentBId);

        var report = await harness.GetRequisitionReportAsync(
            harness.Access(
                harness.DepartmentAId,
                AccessPermissions.DataGlobalRead),
            new RequisitionReportRequest());

        Assert.Equal(2, report.Count);
        Assert.Contains(report, line => line.DepartmentId == harness.DepartmentAId);
        Assert.Contains(report, line => line.DepartmentId == harness.DepartmentBId);
    }

    [Fact]
    public async Task RequisitionReport_GlobalRead_MayFilterToOneDepartment()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddRequisitionAsync(harness.DepartmentAId);
        await harness.AddRequisitionAsync(harness.DepartmentBId);

        var report = await harness.GetRequisitionReportAsync(
            harness.Access(
                harness.DepartmentAId,
                AccessPermissions.DataGlobalRead),
            new RequisitionReportRequest
            {
                DepartmentId = harness.DepartmentBId
            });

        var line = Assert.Single(report);
        Assert.Equal(harness.DepartmentBId, line.DepartmentId);
    }

    [Fact]
    public async Task RequisitionReport_MissingAccessContext_ReturnsEmpty()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddRequisitionAsync(harness.DepartmentAId);

        var report = await harness.GetRequisitionReportAsync(
            accessContext: null,
            new RequisitionReportRequest());

        Assert.Empty(report);
    }

    [Fact]
    public async Task RequisitionReport_NullDepartment_ReturnsEmpty()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddRequisitionAsync(harness.DepartmentAId);

        var report = await harness.GetRequisitionReportAsync(
            harness.Access(departmentId: null),
            new RequisitionReportRequest());

        // A missing department denies access. It never widens it.
        Assert.Empty(report);
    }

    [Fact]
    public async Task RequisitionReport_GlobalReadWithoutDepartment_ReturnsEveryDepartment()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddRequisitionAsync(harness.DepartmentAId);
        await harness.AddRequisitionAsync(harness.DepartmentBId);

        // data.global.read is the only cross-department grant, so a caller
        // with that permission does not need a department of its own.
        var report = await harness.GetRequisitionReportAsync(
            harness.Access(
                departmentId: null,
                AccessPermissions.DataGlobalRead),
            new RequisitionReportRequest());

        Assert.Equal(2, report.Count);
    }

    [Fact]
    public async Task RequisitionReport_CallerSuppliedOtherDepartment_IsDenied()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddRequisitionAsync(harness.DepartmentAId);
        await harness.AddRequisitionAsync(harness.DepartmentBId);

        var report = await harness.GetRequisitionReportAsync(
            harness.Access(harness.DepartmentAId),
            new RequisitionReportRequest
            {
                DepartmentId = harness.DepartmentBId
            });

        Assert.Empty(report);
    }

    [Fact]
    public async Task DeliveryReport_ExcludesOtherDepartments()
    {
        await using var harness = ReportingHarness.Create();

        var deliveryA = await harness.AddDeliveryAsync(harness.DepartmentAId);
        await harness.AddDeliveryAsync(harness.DepartmentBId);

        var report = await harness.GetDeliveryReportAsync(
            harness.Access(harness.DepartmentAId));

        var line = Assert.Single(report);
        Assert.Equal(deliveryA, line.DeliveryId);
    }

    [Fact]
    public async Task DeliveryReport_GlobalRead_ReturnsEveryDepartment()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddDeliveryAsync(harness.DepartmentAId);
        await harness.AddDeliveryAsync(harness.DepartmentBId);

        var report = await harness.GetDeliveryReportAsync(
            harness.Access(
                harness.DepartmentAId,
                AccessPermissions.DataGlobalRead));

        Assert.Equal(2, report.Count);
    }

    [Fact]
    public async Task DeliveryReport_MissingAccessContext_ReturnsEmpty()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddDeliveryAsync(harness.DepartmentAId);

        var report = await harness.GetDeliveryReportAsync(accessContext: null);

        Assert.Empty(report);
    }

    [Fact]
    public async Task RequisitionStatusSummary_ExcludesOtherDepartments()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddRequisitionAsync(harness.DepartmentAId);
        await harness.AddRequisitionAsync(harness.DepartmentAId);
        await harness.AddRequisitionAsync(harness.DepartmentBId);
        await harness.AddRequisitionAsync(harness.DepartmentBId);
        await harness.AddRequisitionAsync(harness.DepartmentBId);

        var summary = await harness.GetRequisitionStatusSummaryAsync(
            harness.Access(harness.DepartmentAId));

        // The aggregate only counts the caller's department, so the
        // unauthorized department can never leak through a total.
        var entry = Assert.Single(summary);
        Assert.Equal(2, entry.Count);
    }

    [Fact]
    public async Task RequisitionStatusSummary_GlobalRead_CountsEveryDepartment()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddRequisitionAsync(harness.DepartmentAId);
        await harness.AddRequisitionAsync(harness.DepartmentBId);
        await harness.AddRequisitionAsync(harness.DepartmentBId);

        var summary = await harness.GetRequisitionStatusSummaryAsync(
            harness.Access(
                harness.DepartmentAId,
                AccessPermissions.DataGlobalRead));

        var entry = Assert.Single(summary);
        Assert.Equal(3, entry.Count);
    }

    [Fact]
    public async Task RequisitionStatusSummary_MissingAccessContext_ReturnsEmpty()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddRequisitionAsync(harness.DepartmentAId);

        var summary = await harness.GetRequisitionStatusSummaryAsync(
            accessContext: null);

        Assert.Empty(summary);
    }

    [Fact]
    public async Task InventoryStockReport_IsSharedAndNotDepartmentFiltered()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddStockAsync("MAIN", "WH-01", "000001", 5m);
        await harness.AddStockAsync("ANNEX", "WH-02", "000002", 7m);

        var report = await harness.GetInventoryStockReportAsync(
            harness.Access(harness.DepartmentAId));

        // Warehouse stock is shared, so both warehouses stay visible.
        Assert.Equal(2, report.Count);
        Assert.Equal(
            new[] { "ANNEX", "MAIN" },
            report.Select(line => line.WarehouseName)
                .OrderBy(name => name)
                .ToArray());
    }

    [Fact]
    public async Task InventoryStockReport_RemainsAvailableWithoutAccessContext()
    {
        await using var harness = ReportingHarness.Create();

        await harness.AddStockAsync("MAIN", "WH-01", "000001", 5m);

        var report = await harness.GetInventoryStockReportAsync(
            accessContext: null);

        Assert.Single(report);
    }

    [Fact]
    public void EveryReportingAction_RequiresAFunctionalPolicy()
    {
        var actions = typeof(ReportingController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method =>
                method.DeclaringType == typeof(ReportingController) &&
                !method.IsSpecialName)
            .ToArray();

        Assert.NotEmpty(actions);

        foreach (var action in actions)
        {
            var policies = action
                .GetCustomAttributes<AuthorizeAttribute>()
                .Select(attribute => attribute.Policy ?? string.Empty)
                .ToArray();

            if (action.Name == nameof(ReportingController.GetDeliveryReport))
            {
                Assert.Contains("permission:deliveries.read", policies);
                Assert.Contains("delivery-operations", policies);
                policies = policies.Where(policy => policy != "delivery-operations").ToArray();
            }

            Assert.True(
                policies.Length > 0,
                $"{nameof(ReportingController)}.{action.Name} has no permission policy.");

            Assert.All(policies, policy =>
            {
                Assert.StartsWith("permission:", policy);
                Assert.DoesNotContain("data.global.read", policy);
            });
        }
    }

    [Fact]
    public void RsmiReport_KeepsItsOwnFunctionalPermission()
    {
        var policies = typeof(ReportingController)
            .GetMethod(nameof(ReportingController.GetMonthlyRsmiReport))!
            .GetCustomAttributes<AuthorizeAttribute>()
            .Select(attribute => attribute.Policy)
            .ToArray();

        Assert.Contains("permission:reports.rsmi.read", policies);
    }

    private sealed class ReportingHarness : IAsyncDisposable
    {
        private readonly RequisitionsDbContext _requisitionsDb;
        private readonly InventoryDbContext _inventoryDb;
        private readonly DeliveryDbContext _deliveryDb;
        private readonly OrganizationDbContext _organizationDb;
        private UnitOfMeasure? _unit;
        private int _sequence;

        private ReportingHarness(
            RequisitionsDbContext requisitionsDb,
            InventoryDbContext inventoryDb,
            DeliveryDbContext deliveryDb,
            OrganizationDbContext organizationDb,
            Guid departmentAId,
            Guid departmentBId)
        {
            _requisitionsDb = requisitionsDb;
            _inventoryDb = inventoryDb;
            _deliveryDb = deliveryDb;
            _organizationDb = organizationDb;
            DepartmentAId = departmentAId;
            DepartmentBId = departmentBId;
        }

        public Guid DepartmentAId { get; }

        public Guid DepartmentBId { get; }

        public static ReportingHarness Create()
        {
            var suffix = Guid.NewGuid().ToString("N");

            var requisitionsDb = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseInMemoryDatabase($"reporting-requisitions-{suffix}")
                    .Options);

            var inventoryDb = new InventoryDbContext(
                new DbContextOptionsBuilder<InventoryDbContext>()
                    .UseInMemoryDatabase($"reporting-inventory-{suffix}")
                    .Options);

            var deliveryDb = new DeliveryDbContext(
                new DbContextOptionsBuilder<DeliveryDbContext>()
                    .UseInMemoryDatabase($"reporting-delivery-{suffix}")
                    .Options);

            var organizationDb = new OrganizationDbContext(
                new DbContextOptionsBuilder<OrganizationDbContext>()
                    .UseInMemoryDatabase($"reporting-organization-{suffix}")
                    .Options);

            return new ReportingHarness(
                requisitionsDb,
                inventoryDb,
                deliveryDb,
                organizationDb,
                Guid.NewGuid(),
                Guid.NewGuid());
        }

        public AccessContext Access(
            Guid? departmentId,
            params string[] permissions)
        {
            return new AccessContext(
                Guid.NewGuid(),
                Guid.NewGuid(),
                departmentId,
                permissions);
        }

        public async Task<Guid> AddRequisitionAsync(Guid departmentId)
        {
            _sequence++;

            var requisition = new Requisition(
                Guid.NewGuid(),
                departmentId,
                Guid.NewGuid(),
                "Office supplies");

            requisition.AssignRequisitionNumber($"CS-26-12-{_sequence:000}");

            requisition.AddItem(new RequisitionItem(
                requisition.Id,
                Guid.NewGuid(),
                Guid.NewGuid(),
                1m,
                10m));

            _requisitionsDb.Requisitions.Add(requisition);

            await _requisitionsDb.SaveChangesAsync();

            return requisition.Id;
        }

        public async Task<Guid> AddDeliveryAsync(Guid departmentId)
        {
            _sequence++;

            var requisitionId = await AddRequisitionAsync(departmentId);

            var delivery = new DeliveryEntity(
                $"DR-202612-{_sequence:000}",
                requisitionId,
                Guid.NewGuid());

            delivery.AddItem(new DeliveryItem(
                Guid.NewGuid(),
                Guid.NewGuid(),
                2m));

            _deliveryDb.Deliveries.Add(delivery);

            await _deliveryDb.SaveChangesAsync();

            return delivery.Id;
        }

        public async Task AddStockAsync(
            string warehouseName,
            string locationCode,
            string stockNumber,
            decimal quantity)
        {
            if (_unit is null)
            {
                _unit = new UnitOfMeasure("PC", "Piece");
                _inventoryDb.UnitsOfMeasure.Add(_unit);
            }

            var unit = _unit;
            var item = new InventoryItem(
                $"ITEM-{stockNumber}",
                stockNumber,
                $"Item {stockNumber}",
                Guid.NewGuid(),
                unit.Id);
            var warehouse = new Warehouse(locationCode, warehouseName);
            var location = new StorageLocation(warehouse.Id, locationCode, locationCode);
            var balance = new InventoryLocationStockBalance(item.Id, location.Id);

            balance.IncreaseStock(quantity);

            _inventoryDb.InventoryItems.Add(item);
            _inventoryDb.Warehouses.Add(warehouse);
            _inventoryDb.StorageLocations.Add(location);
            _inventoryDb.InventoryLocationStockBalances.Add(balance);

            await _inventoryDb.SaveChangesAsync();
        }

        public Task<IReadOnlyCollection<global::Reporting.Domain.Entities.RequisitionReport>>
            GetRequisitionReportAsync(
                AccessContext? accessContext,
                RequisitionReportRequest request)
        {
            return CreateService(accessContext)
                .GetRequisitionReportAsync(request);
        }

        public Task<IReadOnlyCollection<global::Reporting.Domain.Entities.DeliveryReport>>
            GetDeliveryReportAsync(AccessContext? accessContext)
        {
            return CreateService(accessContext)
                .GetDeliveryReportAsync(new DeliveryReportRequest());
        }

        public Task<IReadOnlyCollection<global::Reporting.Domain.Entities.RequisitionStatusSummary>>
            GetRequisitionStatusSummaryAsync(AccessContext? accessContext)
        {
            return CreateService(accessContext)
                .GetRequisitionStatusSummaryAsync();
        }

        public Task<IReadOnlyCollection<global::Reporting.Domain.Entities.InventoryStockReport>>
            GetInventoryStockReportAsync(AccessContext? accessContext)
        {
            return CreateService(accessContext)
                .GetInventoryStockReportAsync(new InventoryStockReportRequest());
        }

        private IReportingService CreateService(AccessContext? accessContext)
        {
            IReportingRepository repository = new global::Reporting.Infrastructure
                .Persistence.Repositories.ReportingRepository(
                    _inventoryDb,
                    _requisitionsDb,
                    _deliveryDb,
                    _organizationDb);

            return new ReportingService(
                repository,
                new FakeAccessContextProvider(accessContext));
        }

        public async ValueTask DisposeAsync()
        {
            await _requisitionsDb.DisposeAsync();
            await _inventoryDb.DisposeAsync();
            await _deliveryDb.DisposeAsync();
            await _organizationDb.DisposeAsync();
        }
    }

    private sealed class FakeAccessContextProvider(AccessContext? accessContext)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(accessContext);
        }
    }
}
