
using BuildingBlocks.Application.Caching;
using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Navigation.Application.DTOs;
using Navigation.Application.Interfaces;
using Navigation.Domain.Entities;
using Navigation.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

public sealed class GroupMenuVisibilityService(
    OrganizationDbContext organizationDbContext,
    NavigationDbContext navigationDbContext,
    IAccessContextProvider accessContextProvider,
    ICacheService? cache = null)
    : IGroupMenuVisibilityService
{
    private const string CacheKeyPrefix = "navigation:menu-visibility:";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    private static readonly HashSet<string> OperationalDeliveryMenuNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "Fulfillment",
            "FulfillmentQueue",
            "FulfillmentProcessing",
            "DeliveryDispatch",
            "ReceivingExceptions"
        };

    public async Task<IReadOnlyList<MenuItemResponse>> GetVisibleMenuItemsAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        if (employeeId == Guid.Empty)
        {
            return [];
        }

        if (cache is null)
        {
            return await LoadVisibleMenuItemsAsync(employeeId, cancellationToken);
        }

        return await cache.GetOrCreateAsync(
            $"{CacheKeyPrefix}{employeeId:N}",
            token => LoadVisibleMenuItemsAsync(employeeId, token),
            CacheDuration,
            cancellationToken);
    }

    private async Task<List<MenuItemResponse>> LoadVisibleMenuItemsAsync(
        Guid employeeId,
        CancellationToken cancellationToken)
    {
        // Find the employee's active groups.
        var groupIds = await (
            from member in organizationDbContext.GroupMembers
            join employeeGroup in organizationDbContext.Groups
                on member.GroupId equals employeeGroup.Id
            where member.EmployeeId == employeeId
                  && employeeGroup.IsActive
            select member.GroupId
        )
        .Distinct()
        .ToListAsync(cancellationToken);

        if (groupIds.Count == 0)
        {
            return [];
        }

        // Find menus assigned to any of the employee's active groups.
        var assignedMenuIds = await navigationDbContext.GroupMenuItems
            .AsNoTracking()
            .Where(assignment => groupIds.Contains(assignment.GroupId))
            .Select(assignment => assignment.MenuItemId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (assignedMenuIds.Count == 0)
        {
            return [];
        }

        // Load the whole catalog so ancestors can be resolved.
        var allMenus = await navigationDbContext.MenuItems
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var menusById = allMenus.ToDictionary(menu => menu.Id);
        var visibleMenuIds = new HashSet<Guid>();

        foreach (var menuId in assignedMenuIds)
        {
            if (!menusById.TryGetValue(menuId, out var assignedMenu))
            {
                continue;
            }

            var branch = new List<MenuItem>();
            var visited = new HashSet<Guid>();
            var currentMenu = assignedMenu;
            var isBranchVisible = true;

            // Walk from the assigned menu to the root. The assigned menu and
            // every ancestor must be active; otherwise the branch is hidden so
            // an inactive parent never leaves an orphaned child in navigation.
            while (true)
            {
                if (!visited.Add(currentMenu.Id) || !currentMenu.IsActive)
                {
                    isBranchVisible = false;
                    break;
                }

                branch.Add(currentMenu);

                if (currentMenu.ParentMenuItemId is not Guid parentId)
                {
                    break;
                }

                if (!menusById.TryGetValue(parentId, out var parentMenu))
                {
                    isBranchVisible = false;
                    break;
                }

                currentMenu = parentMenu;
            }

            if (!isBranchVisible)
            {
                continue;
            }

            foreach (var menu in branch)
            {
                visibleMenuIds.Add(menu.Id);
            }
        }

        var canSeeOperationalDeliveryMenus =
            await CanSeeOperationalDeliveryMenusAsync(cancellationToken);

        return allMenus
            .Where(menu => visibleMenuIds.Contains(menu.Id))
            .Where(menu => canSeeOperationalDeliveryMenus ||
                !IsOperationalDeliveryMenu(menu))
            .OrderBy(menu => menu.SortOrder)
            .ThenBy(menu => menu.Name)
            .Select(menu => new MenuItemResponse(
                Id: menu.Id,
                Name: menu.Name,
                Label: menu.Label,
                Route: menu.Route,
                Icon: menu.Icon,
                ParentMenuItemId: menu.ParentMenuItemId,
                SortOrder: menu.SortOrder,
                IsActive: menu.IsActive,
                CreatedAtUtc: menu.CreatedAtUtc,
                UpdatedAtUtc: menu.UpdatedAtUtc))
            .ToList();
    }

    private async Task<bool> CanSeeOperationalDeliveryMenusAsync(
        CancellationToken cancellationToken)
    {
        var access = await accessContextProvider.GetAsync(cancellationToken);

        if (access is null)
            return false;

        if (access.IsSystemAdministrator)
            return true;

        if (access.DepartmentId is not Guid departmentId)
            return false;

        // Only employees of the designated active processing department see the
        // operational Delivery menus. Requesting departments never receive them,
        // even when a group was assigned the menu item.
        return await organizationDbContext.Departments
            .AsNoTracking()
            .AnyAsync(
                department =>
                    department.Id == departmentId &&
                    department.IsActive &&
                    department.IsProcessingDepartment,
                cancellationToken);
    }

    private static bool IsOperationalDeliveryMenu(MenuItem menu)
    {
        if (OperationalDeliveryMenuNames.Contains(menu.Name))
            return true;

        if (string.IsNullOrWhiteSpace(menu.Route))
            return false;

        var route = menu.Route.Trim();

        return route.StartsWith("/fulfillment", StringComparison.OrdinalIgnoreCase) ||
               route.Equals("/deliveries", StringComparison.OrdinalIgnoreCase) ||
               route.StartsWith("/deliveries/", StringComparison.OrdinalIgnoreCase);
    }
}
