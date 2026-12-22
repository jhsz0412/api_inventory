using ClosedXML.Excel;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using System.Globalization;

namespace Inventory.Infrastructure.Spreadsheets;

public sealed class ClosedXmlInventorySpreadsheetCodec : IInventorySpreadsheetCodec
{
    public IReadOnlyList<InventorySpreadsheetRow> Read(
        Stream stream, string sheetName, IReadOnlyList<string> headers)
    {
        using var workbook = OpenWorkbook(stream);
        if (!workbook.TryGetWorksheet(sheetName, out var sheet))
            throw new ArgumentException($"The workbook must contain a worksheet named '{sheetName}'.");

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in sheet.Row(1).CellsUsed())
        {
            var header = cell.GetString().Trim();
            if (headers.Contains(header, StringComparer.OrdinalIgnoreCase) &&
                !columns.TryAdd(header, cell.Address.ColumnNumber))
            {
                throw new ArgumentException($"The sheet has more than one '{header}' column.");
            }
        }

        var missing = headers.Where(header => !columns.ContainsKey(header)).ToArray();
        if (missing.Length > 0)
            throw new ArgumentException($"The sheet is missing required columns: {string.Join(", ", missing)}.");

        var rows = new List<InventorySpreadsheetRow>();
        foreach (var row in sheet.RowsUsed().Where(row => row.RowNumber() > 1))
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in headers)
            {
                var cell = row.Cell(columns[header]);
                if (cell.HasFormula)
                    throw new ArgumentException($"Cell {cell.Address} must contain a value.");

                var value = cell.DataType == XLDataType.Number
                    ? cell.GetDouble().ToString("G", CultureInfo.InvariantCulture)
                    : cell.GetString().Trim();
                if (value.Length > 0)
                    values.Add(header, value);
            }

            if (values.Count > 0)
                rows.Add(new(row.RowNumber(), values));
        }

        return rows;
    }

    public byte[] Write(string sheetName, IReadOnlyList<string> headers, IEnumerable<object?[]> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(sheetName);
        for (var column = 1; column <= headers.Count; column++)
        {
            var header = headers[column - 1];
            var cell = sheet.Cell(1, column);
            cell.Value = header;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
            var isQuantity = header is "Quantity On Hand" or "Reorder Level";
            sheet.Column(column).Style.NumberFormat.Format = isQuantity ? "0.####" : "@";
            sheet.Column(column).Width = header is "Name" or "Description" or "Remarks" ? 38 : 23;
        }

        sheet.SheetView.FreezeRows(1);
        var rowNumber = 2;
        foreach (var row in rows)
        {
            for (var column = 1; column <= headers.Count; column++)
            {
                var cell = sheet.Cell(rowNumber, column);
                switch (row[column - 1])
                {
                    case decimal number when (decimal)(double)number == number:
                        cell.Value = (double)number;
                        break;
                    case decimal number:
                        cell.Style.NumberFormat.Format = "@";
                        cell.Value = number.ToString(CultureInfo.InvariantCulture);
                        break;
                    case string value:
                        cell.Value = value;
                        break;
                }
            }

            rowNumber++;
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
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
