using ClosedXML.Excel;
using Organization.Application.Contracts;
using Organization.Application.DTOs.Employees;
using System.Globalization;

namespace Organization.Infrastructure.Spreadsheets;

public sealed class ClosedXmlEmployeeSpreadsheetCodec
    : IEmployeeSpreadsheetCodec
{
    private const string SheetName = "Employees";

    private static readonly string[] Headers =
    [
        "Employee Number",
        "First Name",
        "Middle Name",
        "Last Name",
        "Department Code",
        "Position Code",
        "Work Email",
        "Contact Number",
        "Status"
    ];

    public IReadOnlyList<EmployeeImportRow> Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        XLWorkbook workbook;

        try
        {
            workbook = new XLWorkbook(stream);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw new ArgumentException(
                "The uploaded file is not a valid .xlsx workbook.",
                nameof(stream),
                exception);
        }

        using (workbook)
        {
            if (workbook.Worksheets.Count == 0)
            {
                throw new ArgumentException(
                    "The workbook does not contain any worksheets.",
                    nameof(stream));
            }

            var worksheet = workbook.Worksheets.First();
            var headerRow = worksheet.Row(1);
            var lastHeaderColumn =
                headerRow.LastCellUsed()?.Address.ColumnNumber ?? 0;
            var columnIndexes = new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase);

            for (var column = 1; column <= lastHeaderColumn; column++)
            {
                var header = ReadCellText(headerRow.Cell(column));

                if (header is not null)
                {
                    columnIndexes[header] = column;
                }
            }

            var missingHeaders = Headers
                .Where(header => !columnIndexes.ContainsKey(header))
                .ToArray();

            if (missingHeaders.Length > 0)
            {
                throw new ArgumentException(
                    "The sheet is missing required column(s): " +
                    string.Join(", ", missingHeaders) + ".");
            }

            var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;
            var rows = new List<EmployeeImportRow>();

            for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
            {
                var row = worksheet.Row(rowNumber);
                var values = Headers.ToDictionary(
                    header => header,
                    header => ReadCellText(row.Cell(columnIndexes[header])));

                if (values.Values.All(value => value is null))
                {
                    continue;
                }

                rows.Add(new EmployeeImportRow(
                    rowNumber,
                    values["Employee Number"],
                    values["First Name"],
                    values["Middle Name"],
                    values["Last Name"],
                    values["Department Code"],
                    values["Position Code"],
                    values["Work Email"],
                    values["Contact Number"],
                    values["Status"]));
            }

            return rows;
        }
    }

    public void Write(
        Stream stream,
        IReadOnlyCollection<EmployeeSpreadsheetRow> rows)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(rows);

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add(SheetName);

        for (var column = 0; column < Headers.Length; column++)
        {
            var cell = worksheet.Cell(1, column + 1);
            cell.Value = Headers[column];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        worksheet.SheetView.FreezeRows(1);

        var rowNumber = 2;

        foreach (var row in rows)
        {
            worksheet.Cell(rowNumber, 1).Value = row.EmployeeNumber;
            worksheet.Cell(rowNumber, 2).Value = row.FirstName;
            worksheet.Cell(rowNumber, 3).Value = row.MiddleName ?? string.Empty;
            worksheet.Cell(rowNumber, 4).Value = row.LastName;
            worksheet.Cell(rowNumber, 5).Value = row.DepartmentCode;
            worksheet.Cell(rowNumber, 6).Value = row.PositionCode ?? string.Empty;
            worksheet.Cell(rowNumber, 7).Value = row.WorkEmail ?? string.Empty;
            worksheet.Cell(rowNumber, 8).Value = row.ContactNumber ?? string.Empty;
            worksheet.Cell(rowNumber, 9).Value = row.Status;
            rowNumber++;
        }

        // Employee numbers and codes are identifiers, not quantities, so keep
        // them as text to preserve leading zeros.
        foreach (var column in new[] { 1, 5, 6, 8 })
        {
            worksheet.Column(column).Style.NumberFormat.Format = "@";
        }

        worksheet.Columns(1, Headers.Length).AdjustToContents();

        workbook.SaveAs(stream);

        if (stream.CanSeek)
        {
            stream.Position = 0;
        }
    }

    private static string? ReadCellText(IXLCell cell)
    {
        var text = cell.Value.ToString(CultureInfo.InvariantCulture);

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
