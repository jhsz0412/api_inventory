using InventoryManagement.Api.Integrations;
using InventoryManagement.UnitTests.Caching;
using Navigation.Application.DTOs;
using Navigation.Application.Services;
using Navigation.Domain.Entities;
using Navigation.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Navigation;

public class MenuCachingTests
{
    [Fact]
    public async Task MenuItemService_GetAllAsync_CachesResult_AndUpdateInvalidatesCache()
    {
        // Arrange
        var (navigationDb, organizationDb) = NavigationTestContexts.Create();
        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var cache = new FakeCacheService();
        var service = new MenuItemService(
            new MenuItemRepository(navigation),
            cache);

        Assert.Empty(await service.GetAllAsync());

        // Insert directly through the context, bypassing the service.
        var external = new MenuItem("Reports", "Reports", sortOrder: 1);
        navigation.MenuItems.Add(external);
        await navigation.SaveChangesAsync();

        // The cached catalog is still served.
        Assert.Empty(await service.GetAllAsync());

        // Act: updating through the service invalidates the catalog cache.
        var updated = await service.UpdateAsync(
            external.Id,
            new UpdateMenuItemRequest(
                Name: "Reports",
                Label: "Reports Updated",
                Route: null,
                Icon: null,
                ParentMenuItemId: null,
                SortOrder: 1,
                IsActive: true));

        // Assert
        Assert.NotNull(updated);

        var items = await service.GetAllAsync();
        var item = Assert.Single(items);
        Assert.Equal("Reports Updated", item.Label);
    }

    [Fact]
    public async Task GroupMenuVisibilityService_CachesVisibleMenusPerEmployee()
    {
        // Arrange
        var (navigationDb, organizationDb) = NavigationTestContexts.Create();
        await using var navigation = navigationDb;
        await using var organization = organizationDb;

        var (group, employeeId) =
            await NavigationTestContexts.SeedActiveGroupAsync(organization);

        var menu = new MenuItem("Inventory", "Inventory", sortOrder: 1);
        navigation.MenuItems.Add(menu);
        navigation.GroupMenuItems.Add(new GroupMenuItem(group.Id, menu.Id));
        await navigation.SaveChangesAsync();

        var cache = new FakeCacheService();
        var service = new GroupMenuVisibilityService(
            organization,
            navigation,
            new TestAccessContextProvider(null),
            cache);

        // Act
        var first = await service.GetVisibleMenuItemsAsync(employeeId);

        menu.Deactivate();
        await navigation.SaveChangesAsync();

        var second = await service.GetVisibleMenuItemsAsync(employeeId);

        // Assert: the second call is served from the short-lived cache.
        Assert.Single(first);
        Assert.Single(second);
        Assert.Equal(first[0].Id, second[0].Id);
    }
}
