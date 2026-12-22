using BuildingBlocks.Application.Spreadsheets;
using Navigation.Application.DTOs;
using Navigation.Application.Interfaces;

namespace Navigation.Application.Services;

public sealed class MenuSpreadsheetService(
    IMenuItemService menus,
    IGroupMenuAssignmentService assignments,
    IMenuSpreadsheetGroupLookup groups,
    ISettingsWorkbook workbook,
    ISettingsImportTransaction<MenuSpreadsheetService> transaction)
{
    private const string Name = "Menu Name";
    private const string Parent = "Parent Menu Name";
    private const string Group = "Initial Group Code";
    private const string Status = "Status";
    private static readonly SettingsWorkbookSheet Sheet = new("Menu Items", "menu-items",
        [Name, "Label", "Route", "Icon", Parent, "Sort Order", Status, Group]);
    private static readonly StringComparer KeyComparer = StringComparer.OrdinalIgnoreCase;

    public SettingsWorkbookDownload CreateTemplate() => new(workbook.Write(Sheet, []), Sheet.TemplateFileName);

    public async Task<SettingsWorkbookDownload> ExportAsync(string? search, string? status, CancellationToken token)
    {
        var filter = new SettingsWorkbookFilter(search, status);
        var items = await menus.GetAllAsync(token);
        var byId = items.ToDictionary(item => item.Id);
        var rows = items
            .Select(item => (Item: item, Parent: FindParent(item, byId)))
            .Where(entry => filter.Includes(entry.Item.IsActive) &&
                filter.Matches(entry.Item.Name, entry.Item.Label, entry.Item.Route, entry.Item.Icon, entry.Parent?.Label))
            .Select(entry => new object?[] { entry.Item.Name, entry.Item.Label, entry.Item.Route, entry.Item.Icon,
                entry.Parent?.Name, entry.Item.SortOrder, SettingsWorkbookFilter.StatusText(entry.Item.IsActive), null });
        return new(workbook.Write(Sheet, rows), Sheet.ExportFileName(filter.Status));
    }

    public Task<SettingsImportResult> ImportAsync(Stream stream, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var rows = workbook.Read(stream, Sheet);
        if (rows.Count == 0)
            throw new ArgumentException("The Menu Items worksheet contains no records.");

        return transaction.ImportAsync(() => ApplyAsync(rows, token), token);
    }

    private async Task<SettingsImportResult> ApplyAsync(IReadOnlyList<SettingsWorkbookRow> rows, CancellationToken token)
    {
        var existing = await menus.GetAllAsync(token);
        var byId = existing.ToDictionary(item => item.Id);
        var byName = existing.ToDictionary(item => item.Name, KeyComparer);
        var pending = new Dictionary<string, PendingMenu>(KeyComparer);
        var errors = new List<SettingsImportError>();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var name = row.Required(Name, 100);
                var saved = byName.GetValueOrDefault(name);
                var groupCode = saved is null ? row.Required(Group, 30).ToUpperInvariant() : null;
                var label = row.Required("Label", 150);
                var route = row.Text("Route", 300);
                var icon = row.Text("Icon", 100);
                var parent = row.Text(Parent, 100);
                var order = row.SortOrder();
                var active = row.Active(saved?.IsActive ?? true);
                var parentBefore = saved is null ? null : FindParent(saved, byId)?.Name;

                if (!pending.TryAdd(name, new(row, saved?.Name ?? name, label, route, icon,
                    parent, order, active, groupCode, saved, parentBefore)))
                {
                    throw row.Error(Name, "This menu name appears more than once in the workbook.");
                }
            }
            catch (SettingsWorkbookRowException exception)
            {
                errors.Add(exception.Error);
            }
        }

        var groupCodes = pending.Values.Select(item => item.GroupCode).OfType<string>().Distinct(KeyComparer).ToArray();
        var activeGroups = await groups.GetActiveGroupsByCodeAsync(groupCodes, token);
        foreach (var item in pending.Values)
        {
            if (item.GroupCode is { } code && !activeGroups.ContainsKey(code))
                errors.Add(item.Row.Error(Group, $"Active group code '{code}' was not found.").Error);

            if (item.ParentName is not { } parent)
                continue;

            var parentPending = pending.GetValueOrDefault(parent);
            var active = parentPending?.Active ?? byName.GetValueOrDefault(parent)?.IsActive;
            if (active is null)
                errors.Add(item.Row.Error(Parent, $"Menu '{parent}' was not found.").Error);
            else if (!active.Value && item.NeedsActiveParent)
                errors.Add(item.Row.Error(Parent, "The parent menu must be active.").Error);
        }

        if (errors.Count > 0)
            return SettingsImportResult.Rejected(rows.Count, errors);

        var currentParents = existing.ToDictionary(item => item.Name, item => FindParent(item, byId)?.Name, KeyComparer);
        foreach (var item in pending.Values)
            currentParents[item.Name] = item.ParentName;

        var ordered = OrderMenus(currentParents);
        var visited = ordered.ToHashSet(KeyComparer);
        foreach (var item in pending.Values.Where(item => !visited.Contains(item.Name)))
            errors.Add(item.Row.Error(Parent, "This menu is part of or depends on a circular parent relationship.").Error);

        if (errors.Count > 0)
            return SettingsImportResult.Rejected(rows.Count, errors);

        var created = 0;
        var updated = 0;
        foreach (var name in ordered)
        {
            if (!pending.TryGetValue(name, out var item) || !item.HasChanges)
                continue;

            token.ThrowIfCancellationRequested();
            var parentId = item.ParentName is null ? (Guid?)null : byName[item.ParentName].Id;
            try
            {
                if (item.Existing is null)
                {
                    var groupId = activeGroups[item.GroupCode!];
                    var createdMenu = await menus.CreateAsync(new(item.Name, item.Label, groupId,
                        item.Route, item.Icon, parentId, item.SortOrder), token);
                    await assignments.AssignMenuAsync(groupId, createdMenu.Id, token);
                    if (!item.Active)
                        await menus.DeactivateAsync(createdMenu.Id, token);
                    byName[item.Name] = createdMenu;
                    created++;
                }
                else
                {
                    if (!item.Active && !item.DetailsChanged)
                    {
                        if (!await menus.DeactivateAsync(item.Existing.Id, token))
                            throw new InvalidOperationException("The menu is no longer available.");
                    }
                    else if (await menus.UpdateAsync(item.Existing.Id, new(item.Name, item.Label,
                                 item.Route, item.Icon, parentId, item.SortOrder, item.Active), token) is null)
                    {
                        throw new InvalidOperationException("The menu is no longer available.");
                    }
                    updated++;
                }
            }
            catch (Exception exception) when (
                exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
            {
                return SettingsImportResult.Rejected(rows.Count, [item.Row.Error(Name, exception.Message).Error]);
            }
        }

        return new(rows.Count, created, updated, rows.Count - created - updated, []);
    }

    private static MenuItemResponse? FindParent(MenuItemResponse item, IReadOnlyDictionary<Guid, MenuItemResponse> byId) =>
        item.ParentMenuItemId is Guid id ? byId.GetValueOrDefault(id) : null;

    private static List<string> OrderMenus(IReadOnlyDictionary<string, string?> parents)
    {
        var children = parents.Where(entry => entry.Value is not null)
            .ToLookup(entry => entry.Value!, entry => entry.Key, KeyComparer);
        var queue = new Queue<string>(parents.Where(entry => entry.Value is null).Select(entry => entry.Key));
        var ordered = new List<string>(parents.Count);
        while (queue.TryDequeue(out var parent))
        {
            ordered.Add(parent);
            foreach (var child in children[parent])
                queue.Enqueue(child);
        }

        return ordered;
    }

    private sealed record PendingMenu(
        SettingsWorkbookRow Row, string Name, string Label, string? Route, string? Icon, string? ParentName,
        int SortOrder, bool Active, string? GroupCode, MenuItemResponse? Existing, string? PreviousParent)
    {
        public bool DetailsChanged => Existing is null || Label != Existing.Label || Route != Existing.Route ||
            Icon != Existing.Icon || SortOrder != Existing.SortOrder || !KeyComparer.Equals(ParentName, PreviousParent);
        public bool HasChanges => DetailsChanged || Active != Existing?.IsActive;
        public bool NeedsActiveParent => DetailsChanged || (Active && Existing?.IsActive == false);
    }
}
