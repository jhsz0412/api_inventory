using System.Reflection;
using Inventory.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Inventory;

public class StorageLocationsControllerAuthorizationTests
{
    [Theory]
    [InlineData(nameof(StorageLocationsController.GetAll), "inventory.storage-locations.read")]
    [InlineData(nameof(StorageLocationsController.GetByWarehouse), "inventory.storage-locations.read")]
    [InlineData(nameof(StorageLocationsController.GetById), "inventory.storage-locations.read")]
    [InlineData(nameof(StorageLocationsController.Create), "inventory.storage-locations.create")]
    [InlineData(nameof(StorageLocationsController.Update), "inventory.storage-locations.update")]
    [InlineData(nameof(StorageLocationsController.SetActiveStatus), "inventory.storage-locations.manage")]
    [InlineData(nameof(StorageLocationsController.Delete), "inventory.storage-locations.delete")]
    public void StorageLocationActions_RequireExpectedPermissionPolicy(
        string actionName,
        string permission)
    {
        var action = typeof(StorageLocationsController)
            .GetMethod(actionName, BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal($"permission:{permission}", authorize.Policy);
    }
}
