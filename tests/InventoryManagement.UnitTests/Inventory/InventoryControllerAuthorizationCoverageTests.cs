using System.Reflection;
using Inventory.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Inventory;

/// <summary>
/// Guards the Inventory module against endpoints that have no permission
/// policy at all, and against endpoints that could be opened by the
/// cross-department read permission instead of a functional permission.
/// </summary>
public class InventoryControllerAuthorizationCoverageTests
{
    public static TheoryData<Type> InventoryControllers => new()
    {
        typeof(InventoryItemsController),
        typeof(InventoryCategoriesController),
        typeof(UnitsOfMeasureController),
        typeof(InventoryStockController),
        typeof(InventoryStockCardController),
        typeof(InventoryLocationStockController),
        typeof(WarehousesController),
        typeof(StorageLocationsController)
    };

    [Theory]
    [MemberData(nameof(InventoryControllers))]
    public void EveryInventoryAction_RequiresAFunctionalInventoryPolicy(
        Type controllerType)
    {
        var actions = controllerType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method =>
                method.DeclaringType == controllerType &&
                !method.IsSpecialName)
            .ToArray();

        Assert.NotEmpty(actions);

        foreach (var action in actions)
        {
            var policies = action
                .GetCustomAttributes<AuthorizeAttribute>()
                .Select(authorize => authorize.Policy ?? string.Empty)
                .ToArray();

            Assert.True(
                policies.Length > 0,
                $"{controllerType.Name}.{action.Name} has no permission policy.");

            Assert.All(policies, policy =>
            {
                Assert.StartsWith("permission:inventory.", policy);
                Assert.DoesNotContain("data.global.read", policy);
            });
        }
    }
}
