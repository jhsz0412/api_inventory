using System.Reflection;
using Inventory.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Inventory;

public class InventoryLocationStockControllerAuthorizationTests
{
    [Theory]
    [InlineData(
        nameof(InventoryLocationStockController.GetLocationStockBalance),
        "inventory.stock.read")]
    [InlineData(
        nameof(InventoryLocationStockController.GetLocationStockBalancesByItem),
        "inventory.stock.read")]
    [InlineData(
        nameof(InventoryLocationStockController.GetLocationStockTransactions),
        "inventory.stock.read")]
    [InlineData(
        nameof(InventoryLocationStockController.GetInventoryLocationStockSummary),
        "inventory.stock.read")]
    [InlineData(
        nameof(InventoryLocationStockController.ReceiveStockAtLocation),
        "inventory.stock.receive")]
    [InlineData(
        nameof(InventoryLocationStockController.IssueStockAtLocation),
        "inventory.stock.issue")]
    [InlineData(
        nameof(InventoryLocationStockController.AdjustStockAtLocation),
        "inventory.stock.adjust")]
    public void LocationStockActions_RequireExpectedPermissionPolicy(
        string actionName,
        string permission)
    {
        var action = typeof(InventoryLocationStockController)
            .GetMethod(actionName, BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal($"permission:{permission}", authorize.Policy);
    }

    [Fact]
    public void TransferStock_RequiresIssueAndReceivePermissions()
    {
        var action = typeof(InventoryLocationStockController)
            .GetMethod(
                nameof(InventoryLocationStockController
                    .TransferStockBetweenLocations),
                BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var policies = action
            .GetCustomAttributes<AuthorizeAttribute>()
            .Select(authorize => authorize.Policy)
            .ToArray();

        Assert.Contains("permission:inventory.stock.issue", policies);
        Assert.Contains("permission:inventory.stock.receive", policies);
        Assert.Equal(2, policies.Length);
    }
}
