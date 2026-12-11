using System.Reflection;
using Inventory.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Inventory;

public class WarehousesControllerAuthorizationTests
{
    [Theory]
    [InlineData(nameof(WarehousesController.GetAll), "inventory.warehouses.read")]
    [InlineData(nameof(WarehousesController.GetById), "inventory.warehouses.read")]
    [InlineData(nameof(WarehousesController.Create), "inventory.warehouses.create")]
    [InlineData(nameof(WarehousesController.Update), "inventory.warehouses.update")]
    [InlineData(nameof(WarehousesController.SetActiveStatus), "inventory.warehouses.update")]
    [InlineData(nameof(WarehousesController.Delete), "inventory.warehouses.delete")]
    public void WarehouseActions_RequireExpectedPermissionPolicy(
        string actionName,
        string permission)
    {
        var action = typeof(WarehousesController)
            .GetMethod(actionName, BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal($"permission:{permission}", authorize.Policy);
    }
}
