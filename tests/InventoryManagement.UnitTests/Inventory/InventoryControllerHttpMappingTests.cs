using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Inventory.Presentation.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

/// <summary>
/// Verifies the Inventory controllers map a missing access context to
/// HTTP 403 and do not turn unrelated exceptions into 403.
/// </summary>
public class InventoryControllerHttpMappingTests
{
    [Fact]
    public async Task MissingAccessContext_MapsToForbidden()
    {
        // Arrange
        var service = CreateService(
            InventoryAccessTestData.MissingContextProvider());

        // Act
        var result = await new InventoryCategoriesController(service)
            .GetCategories(default);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(403, objectResult.StatusCode);
    }

    [Fact]
    public async Task MissingAccessContext_OnStockMutation_MapsToForbidden()
    {
        // Arrange
        var service = CreateService(
            InventoryAccessTestData.MissingContextProvider());

        var request = new ReceiveStockAtLocationRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            1m,
            "MISSING-CONTEXT");

        // Act
        var result = await new InventoryLocationStockController(service)
            .ReceiveStockAtLocation(request, default);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(403, objectResult.StatusCode);
    }

    [Fact]
    public async Task MissingAccessContext_OnCreateStock_MapsToForbidden()
    {
        // Arrange
        var service = CreateService(
            InventoryAccessTestData.MissingContextProvider());

        var request = new CreateStockRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            1m,
            0m);

        // Act
        var result = await new InventoryStockController(service)
            .CreateStock(request, default);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(403, objectResult.StatusCode);
    }

    [Fact]
    public async Task MissingAccessContext_OnBarcodeLookup_MapsToForbidden()
    {
        // Arrange
        var service = CreateService(
            InventoryAccessTestData.MissingContextProvider());

        // Act
        var result = await new InventoryStockController(service)
            .GetStockByBarcode("000001", default);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(403, objectResult.StatusCode);
    }

    [Fact]
    public async Task InvalidBarcode_MapsToBadRequest()
    {
        // Arrange
        var service = CreateService(
            InventoryAccessTestData.Provider("inventory.stock.read"));

        // Act
        var result = await new InventoryStockController(service)
            .GetStockByBarcode("not-a-barcode", default);

        // Assert
        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(400, badRequest.StatusCode);
    }

    [Fact]
    public async Task UnknownBarcode_MapsToNotFound()
    {
        // Arrange
        var service = CreateService(
            InventoryAccessTestData.Provider("inventory.stock.read"));

        // Act
        var result = await new InventoryStockController(service)
            .GetStockByBarcode("999999", default);

        // Assert
        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(404, notFound.StatusCode);
    }

    [Fact]
    public async Task MissingAccessContext_OnTransfer_MapsToForbidden()
    {
        // Arrange
        var service = CreateService(
            InventoryAccessTestData.MissingContextProvider());

        var request = new TransferStockRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            1m,
            "MISSING-CONTEXT");

        // Act
        var result = await new InventoryLocationStockController(service)
            .TransferStockBetweenLocations(request, default);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(403, objectResult.StatusCode);
    }

    [Fact]
    public async Task ValidAccessContext_IsNotForbidden()
    {
        // Arrange: a user with no department and no global read.
        var service = CreateService(InventoryAccessTestData.Provider());

        // Act
        var result = await new InventoryCategoriesController(service)
            .GetCategories(default);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(200, okResult.StatusCode);
    }

    [Fact]
    public async Task UnrelatedException_IsNotConvertedToForbidden()
    {
        // Arrange
        var service = CreateService(InventoryAccessTestData.Provider());

        // Act: the service rejects the empty identifier.
        var result = await new InventoryItemsController(service)
            .GetItemById(Guid.Empty, default);

        // Assert
        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(400, badRequest.StatusCode);
    }

    private static InventoryService CreateService(
        BuildingBlocks.Application.Security.IAccessContextProvider provider)
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseInMemoryDatabase($"inventory-controller-{Guid.NewGuid():N}")
            .Options;

        return new InventoryService(
            new InventoryRepository(new InventoryDbContext(options)),
            new FakeItemUsageLookup(),
            provider);
    }

    private sealed class FakeItemUsageLookup : IInventoryItemUsageLookup
    {
        public Task<bool> IsItemOnOpenRequisitionAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<bool> IsItemReferencedByHistoryAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }
    }
}
