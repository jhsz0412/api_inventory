using Planning.Application.Contracts;
using Planning.Application.DTOs.FiscalYears;

namespace Planning.Application.Services.Spreadsheets;

public sealed class FiscalYearSpreadsheetService(
    IFiscalYearService fiscalYears,
    IPlanningWorkbook workbook,
    IPlanningWorkbookTransaction transaction)
{
    private const string CodeColumn = "Fiscal Year Code";
    private const string StartColumn = "Start Date";
    private const string EndColumn = "End Date";
    private const string StatusColumn = "Status";
    private static readonly PlanningWorkbookSheet Sheet =
        new("Fiscal Years", [CodeColumn, "Name", StartColumn, EndColumn, StatusColumn], []);

    public PlanningWorkbookDownload CreateTemplate() =>
        new(workbook.Write((Sheet, [])), "fiscal-years-import-template.xlsx");

    public async Task<PlanningWorkbookDownload> ExportAsync(
        string? search, string? status, CancellationToken cancellationToken)
    {
        var filter = status?.Trim().ToLowerInvariant() switch
        {
            null or "" or "all" => "all",
            "open" => "open",
            "closed" => "closed",
            _ => throw new ArgumentException("Status must be Open, Closed, or all.")
        };
        var term = search?.Trim() ?? string.Empty;
        var years = await fiscalYears.GetAllAsync(cancellationToken);
        var rows = years.Where(year =>
                (filter == "all" || string.Equals(year.Status, filter, StringComparison.OrdinalIgnoreCase)) &&
                (year.Code.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                 year.Name.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .Select(year => new object?[] { year.Code, year.Name, year.StartDate, year.EndDate, year.Status });

        return new(workbook.Write((Sheet, rows)), PlanningSheetRow.ExportFileName("fiscal-years", filter));
    }

    public Task<PlanningImportResult> ImportAsync(Stream stream, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rows = workbook.Read(stream, Sheet)[Sheet.Name];
        if (rows.Count == 0)
            throw new ArgumentException("The Fiscal Years worksheet contains no records.");

        return transaction.ImportAsync(() => ImportRowsAsync(rows, cancellationToken), cancellationToken);
    }

    private async Task<PlanningImportResult> ImportRowsAsync(
        IReadOnlyList<PlanningWorkbookRow> rows, CancellationToken token)
    {
        var existing = await fiscalYears.GetAllAsync(token);
        var byCode = existing.ToDictionary(year => year.Code, StringComparer.OrdinalIgnoreCase);
        var pending = new Dictionary<string, PendingYear>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<PlanningImportError>();

        foreach (var source in rows)
        {
            var row = new PlanningSheetRow(Sheet.Name, source);
            try
            {
                var code = row.Code(CodeColumn, 30);
                var name = row.Required("Name", 100);
                var start = row.Date(StartColumn);
                var end = row.Date(EndColumn);
                if (end <= start)
                    throw row.Error(EndColumn, "End date must be later than the start date.");

                var saved = byCode.GetValueOrDefault(code);
                var open = row.Text(StatusColumn, 6)?.ToLowerInvariant() switch
                {
                    null => saved?.Status != "Closed",
                    "open" => true,
                    "closed" => false,
                    _ => throw row.Error(StatusColumn, "Status must be Open or Closed.")
                };
                if (!pending.TryAdd(code, new(row, code, name, start, end, open, saved)))
                    throw row.Error(CodeColumn, "This code appears more than once in the workbook.");
            }
            catch (WorkbookRowException exception)
            {
                errors.Add(exception.Error);
            }
        }

        foreach (var year in pending.Values)
        {
            var relevantExisting = existing.Where(saved => !pending.ContainsKey(saved.Code));
            var otherPending = pending.Values.Where(other => other.Code != year.Code);
            if (relevantExisting.Any(other => SameName(year.Name, other.Name)) ||
                otherPending.Any(other => SameName(year.Name, other.Name)))
            {
                errors.Add(year.Row.Error("Name", "Another fiscal year has this name.").Error);
            }
            if (relevantExisting.Any(other => year.Overlaps(other.StartDate, other.EndDate)) ||
                otherPending.Any(other => year.Overlaps(other.Start, other.End)))
            {
                errors.Add(year.Row.Error(StartColumn, "The date range overlaps with another fiscal year.").Error);
            }
        }

        if (errors.Count > 0)
            return new(rows.Count, 0, 0, 0, errors);

        var remaining = pending.Values.Where(year => year.HasChanges).ToList();
        var current = existing.ToDictionary(year => year.Code, StringComparer.OrdinalIgnoreCase);
        var created = 0;
        var updated = 0;
        while (remaining.Count > 0)
        {
            var index = remaining.FindIndex(year => current.Values.All(other =>
                SameName(other.Code, year.Code) ||
                (!SameName(other.Name, year.Name) && !year.Overlaps(other.StartDate, other.EndDate))));
            if (index < 0)
                return new(rows.Count, 0, 0, 0, [remaining[0].Row.Error(StartColumn,
                    "These fiscal years cannot be updated in sequence without an interim date or name conflict.").Error]);

            var year = remaining[index];
            remaining.RemoveAt(index);
            try
            {
                var saved = await SaveAsync(year, token);
                current[year.Code] = saved;
                if (year.Existing is null)
                    created++;
                else
                    updated++;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                return new(rows.Count, 0, 0, 0, [year.Row.Error(CodeColumn, exception.Message).Error]);
            }
        }

        return new(rows.Count, created, updated, rows.Count - created - updated, []);
    }

    private async Task<FiscalYearResponse> SaveAsync(PendingYear year, CancellationToken token)
    {
        var saved = year.Existing;
        if (saved is null)
        {
            saved = await fiscalYears.CreateAsync(new(year.Code, year.Name, year.Start, year.End), token);
        }
        else if (year.DetailsChanged)
        {
            saved = await fiscalYears.UpdateAsync(saved.Id, new(year.Code, year.Name, year.Start, year.End), token)
                ?? throw new InvalidOperationException("The fiscal year no longer exists.");
        }

        if ((saved.Status == "Open") != year.Open)
        {
            var changed = year.Open
                ? await fiscalYears.ActivateAsync(saved.Id, token)
                : await fiscalYears.DeactivateAsync(saved.Id, token);
            if (!changed)
                throw new InvalidOperationException("The fiscal year no longer exists.");
        }

        return saved;
    }

    private static bool SameName(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private sealed record PendingYear(
        PlanningSheetRow Row, string Code, string Name, DateOnly Start, DateOnly End, bool Open,
        FiscalYearResponse? Existing)
    {
        public bool DetailsChanged =>
            Existing is null || Existing.Name != Name || Existing.StartDate != Start || Existing.EndDate != End;

        public bool HasChanges => DetailsChanged || (Existing?.Status == "Open") != Open;

        public bool Overlaps(DateOnly start, DateOnly end) => Start <= end && End >= start;
    }
}
