using BuildingBlocks.Application.Security;
using Delivery.Application.Search;
using Inventory.Application.Search;
using Navigation.Application.Interfaces;
using Organization.Application.Search;
using Planning.Application.Search;
using Requisitions.Application.Search;
using Search.Application.DTOs;
using Search.Application.Interfaces;

namespace Search.Application.Services;

/// <summary>
/// Orchestrates the universal search across the dynamic navigation tree and
/// the read-only search contracts owned by each module. Every source is gated
/// by the caller's existing permissions and data scope.
/// </summary>
public sealed class SearchService(
    IAccessContextProvider accessContextProvider,
    IGroupMenuVisibilityService groupMenuVisibilityService,
    IInventoryItemSearchQuery inventoryItemSearchQuery,
    IRequisitionSearchQuery requisitionSearchQuery,
    IDeliverySearchQuery deliverySearchQuery,
    IEmployeeSearchQuery employeeSearchQuery,
    IDepartmentSearchQuery departmentSearchQuery,
    IPpmpSearchQuery ppmpSearchQuery) : ISearchService
{
    private const string MenusReadPermission = "navigation.menus.read";
    private const string InventoryItemsReadPermission = "inventory.items.read";
    private const string RequisitionsReadPermission = "requisitions.read";
    private const string DeliveriesReadPermission = "deliveries.read";
    private const string EmployeesReadPermission = "employees.read";
    private const string DepartmentsReadPermission = "departments.read";
    private const string PpmpReadPermission = "planning.ppmp.read";

    public async Task<SearchResponse> SearchAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var term = (query ?? string.Empty).Trim();
        var items = new List<SearchResultItem>();

        if (term.Length == 0 || limit <= 0)
        {
            return new SearchResponse(term, items);
        }

        var access = await accessContextProvider.GetAsync(cancellationToken);

        // A missing access context means deny, never unrestricted access.
        if (access is null)
        {
            return new SearchResponse(term, items);
        }

        // Accessible pages: reuse the existing group-based menu visibility.
        if (access.HasPermission(MenusReadPermission))
        {
            var menus = await groupMenuVisibilityService.GetVisibleMenuItemsAsync(
                access.EmployeeId,
                cancellationToken);

            var labelsById = menus.ToDictionary(menu => menu.Id, menu => menu.Label);

            foreach (var menu in menus
                .Where(menu =>
                    !string.IsNullOrWhiteSpace(menu.Route)
                    && (Contains(menu.Label, term) || Contains(menu.Name, term)))
                .OrderBy(menu => menu.SortOrder)
                .ThenBy(menu => menu.Label))
            {
                if (items.Count >= limit)
                {
                    break;
                }

                var route = NormalizeRoute(menu.Route);

                if (route is null)
                {
                    continue;
                }

                var description =
                    menu.ParentMenuItemId is Guid parentId
                    && labelsById.TryGetValue(parentId, out var parentLabel)
                        ? $"{parentLabel} / {menu.Label}"
                        : "Page";

                items.Add(new SearchResultItem(
                    Id: menu.Id.ToString(),
                    Type: "page",
                    Title: menu.Label,
                    Description: description,
                    Module: "Pages",
                    Icon: string.IsNullOrWhiteSpace(menu.Icon)
                        ? "layout-grid"
                        : menu.Icon,
                    Route: route));
            }
        }

        var hasGlobalAccess = access.HasGlobalAccess;
        var departmentId = hasGlobalAccess ? null : access.DepartmentId;

        if (items.Count < limit && access.HasPermission(InventoryItemsReadPermission))
        {
            var results = await inventoryItemSearchQuery.SearchAsync(
                term,
                limit,
                cancellationToken);

            foreach (var result in results)
            {
                if (items.Count >= limit)
                {
                    break;
                }

                items.Add(new SearchResultItem(
                    Id: result.Id.ToString(),
                    Type: "inventory-item",
                    Title: result.Name,
                    Description: BuildInventoryDescription(result),
                    Module: "Inventory",
                    Icon: "package",
                    Route: "/inventory/items",
                    Metadata: Metadata(
                        ("itemCode", result.ItemCode),
                        ("stockNumber", result.StockNumber),
                        ("category", result.CategoryName),
                        ("status", result.IsActive ? "Active" : "Inactive"))));
            }
        }

        if (items.Count < limit && access.HasPermission(RequisitionsReadPermission))
        {
            var results = await requisitionSearchQuery.SearchAsync(
                term,
                departmentId,
                hasGlobalAccess,
                limit,
                cancellationToken);

            foreach (var result in results)
            {
                if (items.Count >= limit)
                {
                    break;
                }

                items.Add(new SearchResultItem(
                    Id: result.Id.ToString(),
                    Type: "requisition",
                    Title: result.RequisitionNumber,
                    Description: Truncate(result.Purpose, 160),
                    Module: "Requisitions",
                    Icon: "file-text",
                    Route: $"/requisitions/{result.Id}",
                    Metadata: Metadata(("status", result.Status))));
            }
        }

        if (items.Count < limit && access.HasPermission(DeliveriesReadPermission))
        {
            var results = await deliverySearchQuery.SearchAsync(
                term,
                departmentId,
                hasGlobalAccess,
                limit,
                cancellationToken);

            foreach (var result in results)
            {
                if (items.Count >= limit)
                {
                    break;
                }

                var description = string.IsNullOrWhiteSpace(result.RequisitionNumber)
                    ? $"Delivery · {result.Status}"
                    : $"Requisition {result.RequisitionNumber} · {result.Status}";

                items.Add(new SearchResultItem(
                    Id: result.Id.ToString(),
                    Type: "delivery",
                    Title: result.DeliveryNumber,
                    Description: description,
                    Module: "Delivery",
                    Icon: "truck",
                    Route: "/deliveries",
                    Metadata: Metadata(
                        ("status", result.Status),
                        ("requisitionNumber", result.RequisitionNumber))));
            }
        }

        if (items.Count < limit && access.HasPermission(EmployeesReadPermission))
        {
            var results = await employeeSearchQuery.SearchAsync(
                term,
                departmentId,
                hasGlobalAccess,
                limit,
                cancellationToken);

            foreach (var result in results)
            {
                if (items.Count >= limit)
                {
                    break;
                }

                items.Add(new SearchResultItem(
                    Id: result.Id.ToString(),
                    Type: "employee",
                    Title: result.FullName,
                    Description: string.IsNullOrWhiteSpace(result.DepartmentName)
                        ? result.EmployeeNumber
                        : $"{result.EmployeeNumber} · {result.DepartmentName}",
                    Module: "Organization",
                    Icon: "user",
                    Route: $"/organization/employees?employeeId={result.Id}",
                    Metadata: Metadata(
                        ("employeeNumber", result.EmployeeNumber),
                        ("department", result.DepartmentName),
                        ("status", result.IsActive ? "Active" : "Inactive"))));
            }
        }

        if (items.Count < limit && access.HasPermission(DepartmentsReadPermission))
        {
            var results = await departmentSearchQuery.SearchAsync(
                term,
                limit,
                cancellationToken);

            foreach (var result in results)
            {
                if (items.Count >= limit)
                {
                    break;
                }

                items.Add(new SearchResultItem(
                    Id: result.Id.ToString(),
                    Type: "department",
                    Title: result.Name,
                    Description: result.Code,
                    Module: "Organization",
                    Icon: "building-2",
                    Route: "/organization/departments",
                    Metadata: Metadata(
                        ("code", result.Code),
                        ("status", result.IsActive ? "Active" : "Inactive"))));
            }
        }

        if (items.Count < limit && access.HasPermission(PpmpReadPermission))
        {
            var results = await ppmpSearchQuery.SearchAsync(
                term,
                departmentId,
                hasGlobalAccess,
                limit,
                cancellationToken);

            foreach (var result in results)
            {
                if (items.Count >= limit)
                {
                    break;
                }

                items.Add(new SearchResultItem(
                    Id: result.Id.ToString(),
                    Type: "ppmp",
                    Title: result.Code,
                    Description: string.IsNullOrWhiteSpace(result.Description)
                        ? $"PPMP · {result.Status}"
                        : Truncate(result.Description, 160),
                    Module: "Planning",
                    Icon: "clipboard-list",
                    Route: $"/planning/ppmps/{result.Id}",
                    Metadata: Metadata(("status", result.Status))));
            }
        }

        return new SearchResponse(term, items);
    }

    private static string BuildInventoryDescription(InventoryItemSearchResult result)
    {
        var description = $"{result.ItemCode} · Stock {result.StockNumber}";

        return string.IsNullOrWhiteSpace(result.CategoryName)
            ? description
            : $"{description} · {result.CategoryName}";
    }

    private static bool Contains(string? value, string term)
    {
        return !string.IsNullOrWhiteSpace(value)
               && value.Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = value.Trim();

        return trimmed.Length <= maxLength
            ? trimmed
            : $"{trimmed[..(maxLength - 1)]}…";
    }

    private static IReadOnlyDictionary<string, string?> Metadata(
        params (string Key, string? Value)[] values)
    {
        return values.ToDictionary(entry => entry.Key, entry => entry.Value);
    }

    /// <summary>
    /// Keeps menu routes as internal paths. External URLs and protocol-relative
    /// paths are rejected.
    /// </summary>
    private static string? NormalizeRoute(string? route)
    {
        if (string.IsNullOrWhiteSpace(route))
        {
            return null;
        }

        var value = route.Trim();

        if (value.Contains("://", StringComparison.Ordinal))
        {
            return null;
        }

        value = value.Split('?', '#')[0];

        if (!value.StartsWith('/'))
        {
            value = $"/{value}";
        }

        while (value.Contains("//", StringComparison.Ordinal))
        {
            value = value.Replace("//", "/", StringComparison.Ordinal);
        }

        return value.Length > 1 ? value.TrimEnd('/') : value;
    }
}
