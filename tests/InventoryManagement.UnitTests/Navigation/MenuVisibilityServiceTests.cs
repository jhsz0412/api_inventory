using BuildingBlocks.Application.Security;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Navigation.Domain.Entities;
using Navigation.Infrastructure.Persistence;
using Organization.Domain.Entities;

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
            organization, navigation, new TestAccessContextProvider(null));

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
            organization, navigation, new TestAccessContextProvider(null));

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
            organization, navigation, new TestAccessContextProvider(null));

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
            organization, navigation, new TestAccessContextProvider(null));

        // Act
        var visible = await service.GetVisibleMenuItemsAsync(Guid.NewGuid());

        // Assert
        Assert.Empty(visible);
    }

    [Fact]
    public async Task GetVisibleMenuItemsAsync_ProcessingDepartmentSeesOperationalDeliveryMenus()
    {
        var (navigationDb, organizationDb) =
            NavigationTestContexts.Create();
        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var (group, employeeId) =
            await NavigationTestContexts.SeedActiveGroupAsync(organization);
        var processingDepartment = new Department("WH-001", "Central Warehouse");
        processingDepartment.DesignateAsProcessingDepartment();
        organization.Departments.Add(processingDepartment);
        await organization.SaveChangesAsync();

        var (inventory, parent, queue) =
            await SeedDeliveryNavigationAsync(navigation, group);

        var service = new GroupMenuVisibilityService(
            organization,
            navigation,
            new TestAccessContextProvider(
                new AccessContext(
                    Guid.NewGuid(),
                    employeeId,
                    processingDepartment.Id,
                    [])));

        var visible = await service.GetVisibleMenuItemsAsync(employeeId);

        Assert.Contains(visible, menu => menu.Id == inventory.Id);
        Assert.Contains(visible, menu => menu.Id == parent.Id);
        Assert.Contains(visible, menu => menu.Id == queue.Id);
    }

    [Fact]
    public async Task GetVisibleMenuItemsAsync_RequestingDepartmentNeverGetsOperationalMenus()
    {
        var (navigationDb, organizationDb) =
            NavigationTestContexts.Create();
        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var (group, employeeId) =
            await NavigationTestContexts.SeedActiveGroupAsync(organization);
        var requestingDepartment = new Department("RC-001", "Accounting");
        organization.Departments.Add(requestingDepartment);
        await organization.SaveChangesAsync();

        var (inventory, parent, queue) =
            await SeedDeliveryNavigationAsync(navigation, group);

        var service = new GroupMenuVisibilityService(
            organization,
            navigation,
            new TestAccessContextProvider(
                new AccessContext(
                    Guid.NewGuid(),
                    employeeId,
                    requestingDepartment.Id,
                    [])));

        var visible = await service.GetVisibleMenuItemsAsync(employeeId);

        Assert.Contains(visible, menu => menu.Id == inventory.Id);
        Assert.DoesNotContain(visible, menu => menu.Id == parent.Id);
        Assert.DoesNotContain(visible, menu => menu.Id == queue.Id);
    }

    [Fact]
    public async Task GetVisibleMenuItemsAsync_SystemAdministratorSeesOperationalDeliveryMenus()
    {
        var (navigationDb, organizationDb) =
            NavigationTestContexts.Create();
        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var (group, employeeId) =
            await NavigationTestContexts.SeedActiveGroupAsync(organization);
        var requestingDepartment = new Department("RC-001", "Accounting");
        organization.Departments.Add(requestingDepartment);
        await organization.SaveChangesAsync();

        var (inventory, parent, queue) =
            await SeedDeliveryNavigationAsync(navigation, group);

        var service = new GroupMenuVisibilityService(
            organization,
            navigation,
            new TestAccessContextProvider(
                new AccessContext(
                    Guid.NewGuid(),
                    employeeId,
                    requestingDepartment.Id,
                    [AccessPermissions.DataGlobalRead], isSystemAdministrator: true)));

        var visible = await service.GetVisibleMenuItemsAsync(employeeId);

        Assert.Contains(visible, menu => menu.Id == inventory.Id);
        Assert.Contains(visible, menu => menu.Id == parent.Id);
        Assert.Contains(visible, menu => menu.Id == queue.Id);
    }

    private static async Task<(
        MenuItem Inventory,
        MenuItem Fulfillment,
        MenuItem FulfillmentQueue)> SeedDeliveryNavigationAsync(
        NavigationDbContext navigation,
        Group group)
    {
        var inventory = new MenuItem("Inventory", "Inventory", sortOrder: 1);
        var fulfillment = new MenuItem("Fulfillment", "Fulfillment", sortOrder: 2);
        var queue = new MenuItem(
            "FulfillmentQueue",
            "Fulfillment Queue",
            "/fulfillment",
            parentMenuItemId: fulfillment.Id,
            sortOrder: 1);

        navigation.MenuItems.AddRange(inventory, fulfillment, queue);
        navigation.GroupMenuItems.AddRange(
            new GroupMenuItem(group.Id, inventory.Id),
            new GroupMenuItem(group.Id, fulfillment.Id),
            new GroupMenuItem(group.Id, queue.Id));

        await navigation.SaveChangesAsync();

        return (inventory, fulfillment, queue);
    }
}
