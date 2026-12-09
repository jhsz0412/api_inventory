using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Navigation.Domain.Entities;

namespace InventoryManagement.UnitTests.Navigation;

public class MenuVisibilityServiceTests
{
    [Fact]
    public async Task GetVisibleMenuItemsAsync_ReturnsOnlyActiveAssignedMenus()
    {
        // Arrange
        var (navigationDb, organizationDb) =
            NavigationTestContexts.Create();

        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var (group, employeeId) =
            await NavigationTestContexts.SeedActiveGroupAsync(organization);

        var inventory = new MenuItem(
            "Inventory", "Inventory", sortOrder: 1);
        var items = new MenuItem(
            "InventoryItems",
            "Items",
            "/inventory/items",
            parentMenuItemId: inventory.Id,
            sortOrder: 1);
        var unassigned = new MenuItem(
            "Reports", "Reports", "/reports", sortOrder: 2);
        var inactiveAssigned = new MenuItem(
            "InactiveMenu", "Inactive", "/inactive", sortOrder: 3);
        inactiveAssigned.Deactivate();

        navigation.MenuItems.AddRange(
            inventory, items, unassigned, inactiveAssigned);
        navigation.GroupMenuItems.AddRange(
            new GroupMenuItem(group.Id, inventory.Id),
            new GroupMenuItem(group.Id, items.Id),
            new GroupMenuItem(group.Id, inactiveAssigned.Id));

        await navigation.SaveChangesAsync();

        var service = new GroupMenuVisibilityService(
            organization, navigation);

        // Act
        var visible = await service.GetVisibleMenuItemsAsync(employeeId);

        // Assert
        Assert.Equal(
            ["Inventory", "InventoryItems"],
            visible.Select(menu => menu.Name).ToArray());
        Assert.DoesNotContain(
            visible, menu => menu.Id == unassigned.Id);
        Assert.DoesNotContain(
            visible, menu => menu.Id == inactiveAssigned.Id);
    }

    [Fact]
    public async Task GetVisibleMenuItemsAsync_IncludesActiveAncestorNotDirectlyAssigned()
    {
        // Arrange
        var (navigationDb, organizationDb) =
            NavigationTestContexts.Create();

        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var (group, employeeId) =
            await NavigationTestContexts.SeedActiveGroupAsync(organization);

        var inventory = new MenuItem(
            "Inventory", "Inventory", sortOrder: 1);
        var items = new MenuItem(
            "InventoryItems",
            "Items",
            "/inventory/items",
            parentMenuItemId: inventory.Id,
            sortOrder: 1);

        navigation.MenuItems.AddRange(inventory, items);
        navigation.GroupMenuItems.Add(
            new GroupMenuItem(group.Id, items.Id));

        await navigation.SaveChangesAsync();

        var service = new GroupMenuVisibilityService(
            organization, navigation);

        // Act
        var visible = await service.GetVisibleMenuItemsAsync(employeeId);

        // Assert
        Assert.Equal(
            [inventory.Id, items.Id],
            visible.Select(menu => menu.Id).ToArray());
    }

    [Fact]
    public async Task GetVisibleMenuItemsAsync_InactiveParentHidesActiveAssignedChild()
    {
        // Arrange
        var (navigationDb, organizationDb) =
            NavigationTestContexts.Create();

        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var (group, employeeId) =
            await NavigationTestContexts.SeedActiveGroupAsync(organization);

        var inventory = new MenuItem(
            "Inventory", "Inventory", sortOrder: 1);
        var items = new MenuItem(
            "InventoryItems",
            "Items",
            "/inventory/items",
            parentMenuItemId: inventory.Id,
            sortOrder: 1);

        inventory.Deactivate();

        navigation.MenuItems.AddRange(inventory, items);
        navigation.GroupMenuItems.AddRange(
            new GroupMenuItem(group.Id, inventory.Id),
            new GroupMenuItem(group.Id, items.Id));

        await navigation.SaveChangesAsync();

        var service = new GroupMenuVisibilityService(
            organization, navigation);

        // Act
        var visible = await service.GetVisibleMenuItemsAsync(employeeId);

        // Assert
        Assert.Empty(visible);

        // Deactivation must not remove the group assignments.
        Assert.Equal(
            2,
            await navigation.GroupMenuItems.CountAsync());
    }

    [Fact]
    public async Task GetVisibleMenuItemsAsync_ReturnsEmptyForEmployeeWithoutGroups()
    {
        // Arrange
        var (navigationDb, organizationDb) =
            NavigationTestContexts.Create();

        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var service = new GroupMenuVisibilityService(
            organization, navigation);

        // Act
        var visible = await service.GetVisibleMenuItemsAsync(Guid.NewGuid());

        // Assert
        Assert.Empty(visible);
    }
}
