using ClosedXML.Excel;
using Organization.Application.Contracts;
using Organization.Application.DTOs.Directory;

namespace Organization.Infrastructure.Spreadsheets;

public sealed class ClosedXmlDirectorySpreadsheetCodec : IDirectorySpreadsheetCodec
{
    private static readonly string[] Headers = ["Code", "Name", "Status"];

    public IReadOnlyList<DirectorySpreadsheetRow> Read(Stream stream, string sheetName)
    {
        using var workbook = OpenWorkbook(stream);
        if (!workbook.TryGetWorksheet(sheetName, out var worksheet))
        {
            throw new ArgumentException($"The workbook must contain a worksheet named '{sheetName}'.");
        }

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in worksheet.Row(1).CellsUsed())
        {
            var header = ReadText(cell);
            if (header is not null &&
                Headers.Contains(header, StringComparer.OrdinalIgnoreCase) &&
                !columns.TryAdd(header, cell.Address.ColumnNumber))
            {
                throw new ArgumentException($"The sheet contains more than one '{header}' column.");
            }
        }

        var missing = Headers.Where(header => !columns.ContainsKey(header)).ToArray();
        if (missing.Length > 0)
        {
            throw new ArgumentException(
                $"The sheet is missing required column(s): {string.Join(", ", missing)}.");
        }

        var rows = new List<DirectorySpreadsheetRow>();
        foreach (var row in worksheet.RowsUsed().SkipWhile(row => row.RowNumber() == 1))
        {
            var code = ReadText(row.Cell(columns["Code"]));
            var name = ReadText(row.Cell(columns["Name"]));
            var status = ReadText(row.Cell(columns["Status"]));
            if (code is not null || name is not null || status is not null)
            {
                rows.Add(new(row.RowNumber(), code, name, status));
            }
        }

        return rows;
    }

    public byte[] Write(string sheetName, IEnumerable<DirectorySpreadsheetRow> rows)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add(sheetName);
        for (var column = 0; column < Headers.Length; column++)
        {
            var cell = worksheet.Cell(1, column + 1);
            cell.Value = Headers[column];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
            worksheet.Column(column + 1).Style.NumberFormat.Format = "@";
        }

        worksheet.SheetView.FreezeRows(1);
        var rowNumber = 2;
        foreach (var row in rows)
        {
            worksheet.Cell(rowNumber, 1).Value = row.Code ?? string.Empty;
            worksheet.Cell(rowNumber, 2).Value = row.Name ?? string.Empty;
            worksheet.Cell(rowNumber, 3).Value = row.Status ?? string.Empty;
            rowNumber++;
        }

        worksheet.Column(1).Width = 24;
        worksheet.Column(2).Width = 45;
        worksheet.Column(3).Width = 14;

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

    private static string? ReadText(IXLCell cell)
    {
        if (cell.HasFormula)
        {
            throw new ArgumentException($"Cell {cell.Address} must contain a value rather than a formula.");
        }

        var value = cell.GetString().Trim();
        return value.Length == 0 ? null : value;
    }
}
