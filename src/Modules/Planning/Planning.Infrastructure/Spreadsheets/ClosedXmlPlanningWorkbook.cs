using System.Globalization;
using ClosedXML.Excel;
using Planning.Application.Contracts;

namespace Planning.Infrastructure.Spreadsheets;

public sealed class ClosedXmlPlanningWorkbook : IPlanningWorkbook
{
    public IReadOnlyDictionary<string, IReadOnlyList<PlanningWorkbookRow>> Read(
        Stream stream, params PlanningWorkbookSheet[] sheets)
    {
        using var workbook = OpenWorkbook(stream);
        return sheets.ToDictionary(sheet => sheet.Name, sheet => ReadSheet(workbook, sheet));
    }

    public byte[] Write(params (PlanningWorkbookSheet Sheet, IEnumerable<object?[]> Rows)[] sheets)
    {
        using var workbook = new XLWorkbook();
        foreach (var (sheet, rows) in sheets)
        {
            var worksheet = workbook.Worksheets.Add(sheet.Name);
            var column = 1;
            foreach (var header in sheet.Columns)
            {
                var cell = worksheet.Cell(1, column);
                cell.Value = header;
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = sheet.DisplayColumns.Contains(header)
                    ? XLColor.LightBlue
                    : XLColor.LightGray;
                worksheet.Column(column).Style.NumberFormat.Format = "@";
                worksheet.Column(column).Width = header is "Description" or "Approval History" ? 44 : 24;
                column++;
            }

            worksheet.SheetView.FreezeRows(1);
            var rowNumber = 2;
            foreach (var row in rows)
            {
                for (var index = 0; index < row.Length; index++)
                {
                    var cell = worksheet.Cell(rowNumber, index + 1);
                    switch (row[index])
                    {
                        case decimal amount when (decimal)(double)amount == amount:
                            cell.Style.NumberFormat.Format = "0.####";
                            cell.Value = (double)amount;
                            break;
                        case decimal amount:
                            cell.Value = amount.ToString(CultureInfo.InvariantCulture);
                            break;
                        case DateOnly date:
                            cell.Value = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                            break;
                        case string text:
                            cell.Value = text;
                            break;
                    }
                }

                rowNumber++;
            }
        }

        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private static IReadOnlyList<PlanningWorkbookRow> ReadSheet(
        XLWorkbook workbook, PlanningWorkbookSheet sheet)
    {
        if (!workbook.TryGetWorksheet(sheet.Name, out var worksheet))
            throw new ArgumentException($"The workbook must contain the '{sheet.Name}' worksheet.");

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in worksheet.Row(1).CellsUsed())
        {
            var header = ReadCell(cell);
            if (sheet.Columns.Contains(header, StringComparer.OrdinalIgnoreCase) &&
                !columns.TryAdd(header, cell.Address.ColumnNumber))
            {
                throw new ArgumentException($"The '{sheet.Name}' sheet repeats the '{header}' column.");
            }
        }

        var missing = sheet.RequiredColumns.Where(column => !columns.ContainsKey(column)).ToArray();
        if (missing.Length > 0)
            throw new ArgumentException($"The '{sheet.Name}' sheet is missing columns: {string.Join(", ", missing)}.");

        var result = new List<PlanningWorkbookRow>();
        foreach (var row in worksheet.RowsUsed().Where(row => row.RowNumber() > 1))
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (header, index) in columns)
            {
                var value = ReadCell(row.Cell(index));
                if (value.Length > 0)
                    values.Add(header, value);
            }

            if (values.Count > 0)
                result.Add(new(row.RowNumber(), values));
        }

        return result;
    }

    private static string ReadCell(IXLCell cell)
    {
        if (cell.HasFormula)
            throw new ArgumentException($"Cell {cell.Worksheet.Name}!{cell.Address} must contain a value.");

        return cell.DataType switch
        {
            XLDataType.DateTime => cell.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            XLDataType.Number => cell.GetDouble().ToString("G", CultureInfo.InvariantCulture),
            _ => cell.GetString().Trim()
        };
    }

    private static XLWorkbook OpenWorkbook(Stream stream)
    {
        try
        {
            return new XLWorkbook(stream);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw new ArgumentException("The uploaded file is not a valid .xlsx workbook.", exception);
        }
    }
}
