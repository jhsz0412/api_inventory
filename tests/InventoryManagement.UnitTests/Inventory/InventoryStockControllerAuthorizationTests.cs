using System.Reflection;
using Inventory.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Inventory;

public class InventoryStockControllerAuthorizationTests
{
    [Theory]
    [InlineData(nameof(InventoryStockController.GetStockBalances), "inventory.stock.read")]
    [InlineData(nameof(InventoryStockController.CreateStock), "inventory.stock.receive")]
    [InlineData(nameof(InventoryStockController.GetStockBalance), "inventory.stock.read")]
    [InlineData(nameof(InventoryStockController.GetStockByBarcode), "inventory.stock.read")]
    [InlineData(nameof(InventoryStockController.GetStockTransactions), "inventory.stock.read")]
    [InlineData(nameof(InventoryStockController.ReceiveStock), "inventory.stock.receive")]
    [InlineData(nameof(InventoryStockController.IssueStock), "inventory.stock.issue")]
    [InlineData(nameof(InventoryStockController.AdjustStock), "inventory.stock.adjust")]
    public void StockActions_RequireExpectedPermissionPolicy(
        string actionName,
        string permission)
    {
        var action = typeof(InventoryStockController)
            .GetMethod(actionName, BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal($"permission:{permission}", authorize.Policy);
    }
}
