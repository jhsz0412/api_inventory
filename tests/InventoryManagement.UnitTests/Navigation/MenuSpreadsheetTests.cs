using BuildingBlocks.Application.Spreadsheets;
using InventoryManagement.Api.Integrations;
using InventoryManagement.Api.Integrations.SettingsSpreadsheets;
using InventoryManagement.UnitTests.Identity;
using Microsoft.EntityFrameworkCore;
using Navigation.Application.Services;
using Navigation.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Navigation;

public class MenuSpreadsheetTests
{
    private static readonly SettingsWorkbookSheet Sheet = new("Menu Items", "menu-items",
        ["Menu Name", "Label", "Route", "Icon", "Parent Menu Name", "Sort Order", "Status", "Initial Group Code"]);

    [Fact]
    public async Task Import_ResolvesParentsByNameAndOnlyAssignsGroupsForNewMenus()
    {
        var (navigation, organization) = NavigationTestContexts.Create();
        await using var nav = navigation;
        await using var org = organization;
        var (group, _) = await NavigationTestContexts.SeedActiveGroupAsync(org);
        var (anotherGroup, _) = await NavigationTestContexts.SeedActiveGroupAsync(org, "OTHER", "Other");
        var codec = new ClosedXmlSettingsWorkbook();
        var assignments = new GroupMenuAssignmentService(org, nav);
        var service = new MenuSpreadsheetService(new MenuItemService(new MenuItemRepository(nav)),
            assignments, assignments, codec, new ImmediateSettingsTransaction<MenuSpreadsheetService>());

        using var import = new MemoryStream(codec.Write(Sheet, new object?[][]
        {
            ["Items", "Items", "/inventory/items", "package", "Inventory", 2, "Active", "admin"],
            ["Inventory", "Inventory", null, null, null, 1, "Active", "admin"]
        }));

        var created = await service.ImportAsync(import, default);
        Assert.Empty(created.Errors);
        Assert.Equal(2, created.Created);
        var parent = await nav.MenuItems.SingleAsync(item => item.Name == "Inventory");
        var child = await nav.MenuItems.SingleAsync(item => item.Name == "Items");
        Assert.Equal(parent.Id, child.ParentMenuItemId);
        Assert.Equal(2, await nav.GroupMenuItems.CountAsync(link => link.GroupId == group.Id));

        using var update = new MemoryStream(codec.Write(Sheet, new object?[][]
        {
            ["Items", "Catalog", "/inventory/items", "package", "Inventory", 2, "Active", anotherGroup.Code]
        }));
        var updated = await service.ImportAsync(update, default);
        Assert.Equal(1, updated.Updated);
        Assert.Equal("Catalog", child.Label);
        Assert.Equal(2, await nav.GroupMenuItems.CountAsync());
        Assert.False(await nav.GroupMenuItems.AnyAsync(link => link.GroupId == anotherGroup.Id));

        var exported = await service.ExportAsync("Catalog", "active", default);
        using var exportStream = new MemoryStream(exported.Content);
        var row = Assert.Single(codec.Read(exportStream, Sheet));
        Assert.Equal("Inventory", row.Required("Parent Menu Name", 100));
        Assert.Null(row.Text("Initial Group Code", 30));
    }

    [Fact]
    public async Task Import_RejectsCyclesBeforeApplyingAnyChanges()
    {
        var (navigation, organization) = NavigationTestContexts.Create();
        await using var nav = navigation;
        await using var org = organization;
        await NavigationTestContexts.SeedActiveGroupAsync(org);
        var codec = new ClosedXmlSettingsWorkbook();
        var assignments = new GroupMenuAssignmentService(org, nav);
        var service = new MenuSpreadsheetService(new MenuItemService(new MenuItemRepository(nav)),
            assignments, assignments, codec, new ImmediateSettingsTransaction<MenuSpreadsheetService>());

        using var import = new MemoryStream(codec.Write(Sheet, new object?[][]
        {
            ["Safe", "Safe", null, null, null, 1, "Active", "ADMIN"],
            ["First", "First", null, null, "Second", 2, "Active", "ADMIN"],
            ["Second", "Second", null, null, "First", 3, "Active", "ADMIN"]
        }));

        var result = await service.ImportAsync(import, default);

        Assert.Equal(0, result.Created);
        Assert.Equal([3, 4], result.Errors.Select(error => error.RowNumber));
        Assert.All(result.Errors, error => Assert.Equal("Parent Menu Name", error.Column));
        Assert.Empty(await nav.MenuItems.ToListAsync());
        Assert.Empty(await nav.GroupMenuItems.ToListAsync());
    }
}
