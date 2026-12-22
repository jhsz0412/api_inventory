using BuildingBlocks.Application.Spreadsheets;
using ClosedXML.Excel;
using System.Globalization;

namespace InventoryManagement.Api.Integrations.SettingsSpreadsheets;

public sealed class ClosedXmlSettingsWorkbook : ISettingsWorkbook
{
    public IReadOnlyList<SettingsWorkbookRow> Read(Stream stream, SettingsWorkbookSheet sheet)
    {
        using var workbook = Open(stream);
        if (!workbook.TryGetWorksheet(sheet.Name, out var worksheet))
            throw new ArgumentException($"The workbook must contain a worksheet named '{sheet.Name}'.");

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in worksheet.Row(1).CellsUsed())
        {
            var header = ReadCell(cell);
            if (sheet.Columns.Contains(header, StringComparer.OrdinalIgnoreCase) &&
                !columns.TryAdd(header, cell.Address.ColumnNumber))
            {
                throw new ArgumentException($"The sheet repeats the '{header}' column.");
            }
        }

        var missing = sheet.Columns.Where(column => !columns.ContainsKey(column)).ToArray();
        if (missing.Length > 0)
            throw new ArgumentException($"The sheet is missing columns: {string.Join(", ", missing)}.");

        var rows = new List<SettingsWorkbookRow>();
        foreach (var row in worksheet.RowsUsed().Where(row => row.RowNumber() > 1))
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, column) in columns)
            {
                var value = ReadCell(row.Cell(column));
                if (value.Length > 0)
                    values.Add(name, value);
            }
            if (values.Count > 0)
                rows.Add(new(row.RowNumber(), values));
        }

        return rows;
    }

    public byte[] Write(SettingsWorkbookSheet sheet, IEnumerable<object?[]> rows)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add(sheet.Name);
        for (var index = 0; index < sheet.Columns.Count; index++)
        {
            var header = sheet.Columns[index];
            var column = worksheet.Column(index + 1);
            column.Width = header is "Description" or "Email" or "Route" ? 42 : 24;
            column.Style.NumberFormat.Format = header == "Sort Order" ? "0" : "@";
            var cell = worksheet.Cell(1, index + 1);
            cell.Value = header;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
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
                    case string text:
                        cell.Value = text;
                        break;
                    case int number:
                        cell.Value = number;
                        break;
                }
            }
            rowNumber++;
        }

        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private static string ReadCell(IXLCell cell)
    {
        if (cell.HasFormula)
            throw new ArgumentException($"Cell {cell.Address} must contain a value.");

        return cell.DataType == XLDataType.Number
            ? cell.GetDouble().ToString("G", CultureInfo.InvariantCulture)
            : cell.GetString().Trim();
    }

    private static XLWorkbook Open(Stream stream)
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
