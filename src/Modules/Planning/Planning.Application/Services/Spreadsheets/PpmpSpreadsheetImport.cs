using Planning.Application.Contracts;
using Planning.Application.DTOs.FiscalYears;
using Planning.Application.DTOs.Ppmps;

namespace Planning.Application.Services.Spreadsheets;

public sealed partial class PpmpSpreadsheetService
{
    public async Task<PlanningImportResult> ImportAsync(Stream stream, CancellationToken cancellationToken)
    {
        var access = await accessContext.GetAsync(cancellationToken);
        if (access?.DepartmentId is not Guid departmentId)
            throw new UnauthorizedAccessException("You do not have department-scoped access to import PPMPs.");

        var department = await departments.GetByIdAsync(departmentId, cancellationToken);
        if (department is null || !department.IsActive)
            throw new UnauthorizedAccessException("An active department is required to import PPMPs.");

        var sheets = workbook.Read(stream, Plans, Items);
        var headers = sheets[Plans.Name];
        var lines = sheets[Items.Name];
        if (headers.Count == 0)
            throw new ArgumentException("The PPMPs worksheet contains no plans.");

        return await transaction.ImportAsync(
            () => ImportPlansAsync(headers, lines, department, access.EmployeeId, cancellationToken),
            cancellationToken);
    }

    private async Task<PlanningImportResult> ImportPlansAsync(
        IReadOnlyList<PlanningWorkbookRow> headers,
        IReadOnlyList<PlanningWorkbookRow> lines,
        PlanningDepartmentInfo department,
        Guid actorId,
        CancellationToken token)
    {
        var years = (await fiscalYears.GetAllAsync(token))
            .ToDictionary(year => year.Code, StringComparer.OrdinalIgnoreCase);
        var existingPlans = (await ppmps.GetAllAsync(new(DepartmentId: department.Id), token))
            .ToDictionary(plan => plan.FiscalYearId);
        var plans = new Dictionary<Guid, PendingPlan>();
        var errors = new List<PlanningImportError>();

        foreach (var source in headers)
        {
            token.ThrowIfCancellationRequested();
            var row = new PlanningSheetRow(Plans.Name, source);
            try
            {
                var year = ReadOwner(row, department, years);
                var saved = existingPlans.GetValueOrDefault(year.Id);
                var code = row.Code(PpmpCode, 50);
                var description = row.Text(Description, 1000);
                var expectedStatus = saved?.Status ?? "Draft";
                if (row.Text(Status, 30) is { } status &&
                    !string.Equals(status, expectedStatus, StringComparison.OrdinalIgnoreCase))
                    throw row.Error(Status, $"Status is read-only. The current status is {expectedStatus}.");

                var plan = new PendingPlan(row, year, code, description, saved);
                if (saved is null && year.Status == "Closed")
                    throw row.Error(FiscalYearCode, "A PPMP cannot be created for a closed fiscal year.");
                if (plan.HeaderChanged)
                    EnsureEditable(row, saved);
                if (!plans.TryAdd(year.Id, plan))
                    throw row.Error(FiscalYearCode, "The department has more than one PPMP row for this fiscal year.");
            }
            catch (WorkbookRowException exception)
            {
                errors.Add(exception.Error);
            }
        }

        var itemCodes = lines.Select(line => line.Values.GetValueOrDefault(ItemCode))
            .OfType<string>().Where(code => code.Length <= 50)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var inventoryItems = await inventory.GetByCodesAsync(itemCodes, token);

        foreach (var source in lines)
        {
            token.ThrowIfCancellationRequested();
            var row = new PlanningSheetRow(Items.Name, source);
            try
            {
                var year = ReadOwner(row, department, years);
                var code = row.Code(PpmpCode, 50);
                if (!plans.TryGetValue(year.Id, out var plan) || code != plan.Code)
                    throw row.Error(PpmpCode, "Enter a matching fiscal year, department, and PPMP code on the PPMPs worksheet.");

                var itemCode = row.Code(ItemCode, 50);
                if (!inventoryItems.TryGetValue(itemCode, out var item))
                    throw row.Error(ItemCode, $"Inventory item code '{itemCode}' was not found.");

                var quantity = row.Amount(Quantity, positive: true);
                var cost = row.Amount(Cost, optional: true);
                var estimate = decimal.Round(quantity * cost, 4, MidpointRounding.AwayFromZero);
                if (estimate >= PlanningSheetRow.AmountLimit)
                    throw row.Error(Cost, "The estimated total cost exceeds the supported amount.");

                var saved = plan.ExistingItems.GetValueOrDefault(item.Id);
                var change = new PendingItem(row, item.Id, saved, quantity, cost, estimate);
                if (change.HasChanges)
                    EnsureEditable(row, plan.Existing);
                if (saved is null && (!item.IsActive || !item.UnitOfMeasureIsActive))
                    throw row.Error(ItemCode, "The item and its unit of measure must both be active.");
                if (!plan.Lines.TryAdd(item.Id, change))
                    throw row.Error(ItemCode, "This item appears more than once for this PPMP.");
            }
            catch (WorkbookRowException exception)
            {
                errors.Add(exception.Error);
            }
        }

        foreach (var plan in plans.Values)
        {
            var total = plan.ExistingItems.Values.Sum(item => item.EstimatedTotalCost) +
                        plan.Lines.Values.Sum(line => line.CostDifference);
            if (total >= PlanningSheetRow.AmountLimit)
                errors.Add(plan.Row.Error(PpmpCode, "The estimated budget exceeds the supported amount.").Error);
        }

        if (errors.Count > 0)
            return new(headers.Count, 0, 0, 0, errors);

        var created = 0;
        var updated = 0;
        foreach (var plan in plans.Values.Where(plan => plan.HasChanges))
        {
            try
            {
                await ApplyPlanAsync(plan, department.Id, actorId, token);
                if (plan.Existing is null)
                    created++;
                else
                    updated++;
            }
            catch (WorkbookRowException exception)
            {
                return new(headers.Count, 0, 0, 0, [exception.Error]);
            }
        }

        return new(headers.Count, created, updated, headers.Count - created - updated, []);
    }

    private async Task ApplyPlanAsync(PendingPlan plan, Guid departmentId, Guid actorId, CancellationToken token)
    {
        var id = plan.Existing?.Id;
        try
        {
            if (id is null)
            {
                var created = await ppmps.CreateAsync(
                    new(plan.Year.Id, departmentId, plan.Code, plan.Description), actorId, token);
                id = created.Id;
            }
            else if (plan.HeaderChanged && await ppmps.UpdateAsync(
                         id.Value, new(plan.Code, plan.Description), actorId, token) is null)
            {
                throw new InvalidOperationException("The PPMP is no longer available for editing.");
            }
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            throw plan.Row.Error(PpmpCode, exception.Message);
        }

        // Apply reductions first so an edit that fits the final budget also fits between writes.
        foreach (var item in plan.Lines.Values.Where(line => line.HasChanges).OrderBy(line => line.CostDifference))
        {
            try
            {
                var changed = item.Existing is null
                    ? await ppmps.AddItemAsync(
                        id.Value, new(item.InventoryId, item.Quantity, item.Cost), actorId, token)
                    : await ppmps.UpdateItemAsync(
                        id.Value, item.Existing.Id, new(item.Quantity, item.Cost), actorId, token);
                if (changed is null)
                    throw new InvalidOperationException("The PPMP is no longer available for editing.");
            }
            catch (Exception exception) when (
                exception is InvalidOperationException or ArgumentException or KeyNotFoundException)
            {
                throw item.Row.Error(ItemCode, exception.Message);
            }
        }
    }

    private static FiscalYearResponse ReadOwner(
        PlanningSheetRow row, PlanningDepartmentInfo department, IReadOnlyDictionary<string, FiscalYearResponse> years)
    {
        var code = row.Code(DepartmentCode, 30);
        if (!string.Equals(department.Code, code, StringComparison.OrdinalIgnoreCase))
            throw row.Error(DepartmentCode, "You can only import PPMPs for your own department.");

        var yearCode = row.Code(FiscalYearCode, 30);
        return years.GetValueOrDefault(yearCode)
            ?? throw row.Error(FiscalYearCode, $"Fiscal year code '{yearCode}' was not found.");
    }

    private static void EnsureEditable(PlanningSheetRow row, PpmpResponse? existing)
    {
        if (existing is not null && existing.Status is not ("Draft" or "ReturnedForRevision"))
            throw row.Error(PpmpCode, "Only Draft or Returned for Revision PPMPs can be changed.");
    }

    private sealed record PendingPlan(
        PlanningSheetRow Row, FiscalYearResponse Year, string Code, string? Description, PpmpResponse? Existing)
    {
        public Dictionary<Guid, PpmpItemResponse> ExistingItems { get; } =
            Existing?.Items.ToDictionary(item => item.InventoryItemId) ?? [];
        public Dictionary<Guid, PendingItem> Lines { get; } = [];
        public bool HeaderChanged => Existing is null || Existing.Code != Code || Existing.Description != Description;
        public bool HasChanges => HeaderChanged || Lines.Values.Any(line => line.HasChanges);
    }

    private sealed record PendingItem(
        PlanningSheetRow Row, Guid InventoryId, PpmpItemResponse? Existing, decimal Quantity, decimal Cost, decimal Estimate)
    {
        public bool HasChanges => Existing is null || Existing.PlannedQuantity != Quantity || Existing.EstimatedUnitCost != Cost;
        public decimal CostDifference => Estimate - (Existing?.EstimatedTotalCost ?? 0m);
    }
}
