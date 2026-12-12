using System.Reflection;
using Inventory.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Inventory;

public class InventoryStockCardControllerAuthorizationTests
{
    [Fact]
    public void StockCardActions_RequireExpectedPermissionPolicy()
    {
        var action = typeof(InventoryStockCardController)
            .GetMethod(
                nameof(InventoryStockCardController.GetStockCard),
                BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(
            "permission:inventory.stock-card.read",
            authorize.Policy);
    }
}
