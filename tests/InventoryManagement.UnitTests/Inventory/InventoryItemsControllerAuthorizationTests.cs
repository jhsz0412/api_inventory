using System.Reflection;
using Inventory.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Inventory;

public class InventoryItemsControllerAuthorizationTests
{
    [Theory]
    [InlineData(nameof(InventoryItemsController.GetItems), "inventory.items.read")]
    [InlineData(nameof(InventoryItemsController.GetItemById), "inventory.items.read")]
    [InlineData(nameof(InventoryItemsController.CreateItem), "inventory.items.create")]
    [InlineData(nameof(InventoryItemsController.UpdateItem), "inventory.items.update")]
    [InlineData(nameof(InventoryItemsController.DeleteItem), "inventory.items.delete")]
    [InlineData(nameof(InventoryItemsController.RestoreItem), "inventory.items.restore")]
    [InlineData(nameof(InventoryItemsController.PermanentlyDeleteItem), "inventory.items.delete-permanent")]
    public void ItemActions_RequireExpectedPermissionPolicy(
        string actionName,
        string permission)
    {
        var action = typeof(InventoryItemsController)
            .GetMethod(actionName, BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal($"permission:{permission}", authorize.Policy);
    }
}
