using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Navigation.Application.DTOs;
using Navigation.Application.Services;
using Navigation.Domain.Entities;
using Navigation.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Navigation;

public class MenuLifecycleTests
{
    [Fact]
    public async Task DeactivateAsync_PreservesGroupAssignments_AndReactivationRestoresVisibility()
    {
        // Arrange
        var (navigationDb, organizationDb) =
            NavigationTestContexts.Create();

        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var (group, employeeId) =
            await NavigationTestContexts.SeedActiveGroupAsync(organization);

        var menu = new MenuItem(
            "Inventory", "Inventory", sortOrder: 1);

        navigation.MenuItems.Add(menu);
        await navigation.SaveChangesAsync();

        var assignmentService = new GroupMenuAssignmentService(
            organization, navigation);
        var visibilityService = new GroupMenuVisibilityService(
            organization, navigation, new TestAccessContextProvider(null));
        var menuService = new MenuItemService(
            new MenuItemRepository(navigation));

        await assignmentService.AssignMenuAsync(group.Id, menu.Id);

        // Act - deactivate the menu.
        var deactivated = await menuService.DeactivateAsync(menu.Id);

        // Assert - the menu is hidden but the group assignment is preserved.
        Assert.True(deactivated);
        Assert.False(menu.IsActive);
        Assert.Equal(
            1,
            await navigation.GroupMenuItems.CountAsync());
        Assert.Empty(
            await visibilityService.GetVisibleMenuItemsAsync(employeeId));

        // Act - reactivate the same menu without reassigning it.
        var reactivated = await menuService.UpdateAsync(
            menu.Id,
            new UpdateMenuItemRequest(
                Name: "Inventory",
                Label: "Inventory",
                Route: null,
                Icon: null,
                ParentMenuItemId: null,
                SortOrder: 1,
                IsActive: true));

        // Assert - the original assignment makes the menu visible again.
        Assert.NotNull(reactivated);
        Assert.True(reactivated.IsActive);
        Assert.Equal(
            1,
            await navigation.GroupMenuItems.CountAsync());

        var visible =
            await visibilityService.GetVisibleMenuItemsAsync(employeeId);

        var visibleMenu = Assert.Single(visible);
        Assert.Equal(menu.Id, visibleMenu.Id);
        Assert.True(visibleMenu.IsActive);
    }

    [Fact]
    public async Task RemoveMenuAsync_DeletesOnlyTheAssignment_NotTheMenuItem()
    {
        // Arrange
        var (navigationDb, organizationDb) =
            NavigationTestContexts.Create();

        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var (group, _) =
            await NavigationTestContexts.SeedActiveGroupAsync(organization);

        var menu = new MenuItem(
            "Inventory", "Inventory", sortOrder: 1);

        navigation.MenuItems.Add(menu);
        await navigation.SaveChangesAsync();

        var assignmentService = new GroupMenuAssignmentService(
            organization, navigation);

        await assignmentService.AssignMenuAsync(group.Id, menu.Id);

        // Act
        var removed = await assignmentService.RemoveMenuAsync(
            group.Id,
            menu.Id);

        // Assert
        Assert.True(removed);
        Assert.Equal(
            0,
            await navigation.GroupMenuItems.CountAsync());
        Assert.Equal(
            1,
            await navigation.MenuItems.CountAsync());
        Assert.True(
            await navigation.MenuItems.AnyAsync(item => item.Id == menu.Id));
    }

    [Fact]
    public async Task GetAllAsync_IncludesInactiveMenuItemsForAdministration()
    {
        // Arrange
        var (navigationDb, organizationDb) =
            NavigationTestContexts.Create();

        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var active = new MenuItem(
            "Inventory", "Inventory", sortOrder: 1);
        var inactive = new MenuItem(
            "Reports", "Reports", sortOrder: 2);
        inactive.Deactivate();

        navigation.MenuItems.AddRange(active, inactive);
        await navigation.SaveChangesAsync();

        var menuService = new MenuItemService(
            new MenuItemRepository(navigation));

        // Act
        var catalog = await menuService.GetAllAsync();

        // Assert
        Assert.Equal(2, catalog.Count);
        Assert.Contains(
            catalog,
            menu => menu.Id == inactive.Id && !menu.IsActive);
    }
}
