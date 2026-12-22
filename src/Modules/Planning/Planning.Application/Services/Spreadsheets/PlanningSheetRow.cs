using System.Globalization;
using Planning.Application.Contracts;

namespace Planning.Application.Services.Spreadsheets;

internal sealed class PlanningSheetRow(string sheet, PlanningWorkbookRow row)
{
    public const decimal AmountLimit = 100_000_000_000_000m;

    public string Code(string column, int maxLength) => Required(column, maxLength).ToUpperInvariant();

    public string Required(string column, int maxLength) =>
        Text(column, maxLength) ?? throw Error(column, "Enter a value.");

    public string? Text(string column, int maxLength)
    {
        var text = row.Values.GetValueOrDefault(column);
        if (text?.Length > maxLength)
            throw Error(column, $"Enter at most {maxLength} characters.");
        return text;
    }

    public DateOnly Date(string column) =>
        DateOnly.TryParseExact(row.Values.GetValueOrDefault(column), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw Error(column, "Enter an Excel date or use YYYY-MM-DD.");

    public decimal Amount(string column, bool positive = false, bool optional = false)
    {
        var text = row.Values.GetValueOrDefault(column);
        if (text is null && optional)
            return 0m;

        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount) ||
            amount < 0m || (positive && amount == 0m) || amount >= AmountLimit ||
            decimal.Round(amount, 4) != amount)
        {
            var sign = positive ? "positive" : "non-negative";
            throw Error(column, $"Enter a {sign} number with up to 14 whole digits and four decimal places.");
        }
        return amount;
    }

    public WorkbookRowException Error(string column, string message) =>
        new(new PlanningImportError(sheet, row.Number, column, message));

    public static string ExportFileName(string resource, string filter) =>
        FormattableString.Invariant($"{resource}-{filter}-{DateTime.UtcNow:MM-dd-yyyy}.xlsx");
}

internal sealed class WorkbookRowException(PlanningImportError error) : Exception(error.Message)
{
    public PlanningImportError Error { get; } = error;
}
