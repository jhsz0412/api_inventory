using ClosedXML.Excel;
using Organization.Application.DTOs.Employees;
using Organization.Infrastructure.Spreadsheets;

namespace InventoryManagement.UnitTests.Organization;

public class ClosedXmlEmployeeSpreadsheetCodecTests
{
    private readonly ClosedXmlEmployeeSpreadsheetCodec _codec = new();

    [Fact]
    public void WriteThenRead_RoundTripsRows()
    {
        // Arrange
        var rows = new[]
        {
            new EmployeeSpreadsheetRow(
                "EMP-001",
                "Jane",
                "Middle",
                "Doe",
                "IT",
                "DEV",
                "jane@example.com",
                "09123456789",
                "Active"),
            new EmployeeSpreadsheetRow(
                "EMP-002",
                "John",
                null,
                "Smith",
                "HR",
                null,
                null,
                null,
                "Inactive")
        };

        using var stream = new MemoryStream();

        // Act
        _codec.Write(stream, rows);
        stream.Position = 0;
        var readRows = _codec.Read(stream);

        // Assert
        Assert.Equal(2, readRows.Count);

        var first = readRows[0];
        Assert.Equal(2, first.RowNumber);
        Assert.Equal("EMP-001", first.EmployeeNumber);
        Assert.Equal("Jane", first.FirstName);
        Assert.Equal("Middle", first.MiddleName);
        Assert.Equal("Doe", first.LastName);
        Assert.Equal("IT", first.DepartmentCode);
        Assert.Equal("DEV", first.PositionCode);
        Assert.Equal("jane@example.com", first.WorkEmail);
        Assert.Equal("09123456789", first.ContactNumber);
        Assert.Equal("Active", first.Status);

        var second = readRows[1];
        Assert.Equal(3, second.RowNumber);
        Assert.Equal("EMP-002", second.EmployeeNumber);
        Assert.Null(second.MiddleName);
        Assert.Null(second.PositionCode);
        Assert.Equal("Inactive", second.Status);
    }

    [Fact]
    public void Write_EmptyRows_ProducesHeaderOnlyWorkbook()
    {
        using var stream = new MemoryStream();

        _codec.Write(stream, []);
        stream.Position = 0;

        Assert.Empty(_codec.Read(stream));
    }

    [Fact]
    public void Read_SkipsBlankRows()
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Employees");
        var headers = new[]
        {
            "Employee Number",
            "First Name",
            "Middle Name",
            "Last Name",
            "Department Code",
            "Position Code",
            "Work Email",
            "Contact Number",
            "Status"
        };

        for (var column = 0; column < headers.Length; column++)
        {
            worksheet.Cell(1, column + 1).Value = headers[column];
        }

        worksheet.Cell(2, 1).Value = "EMP-001";
        worksheet.Cell(2, 2).Value = "Jane";
        worksheet.Cell(2, 4).Value = "Doe";
        worksheet.Cell(2, 5).Value = "IT";
        // Row 3 is intentionally blank.
        worksheet.Cell(4, 1).Value = "EMP-002";
        worksheet.Cell(4, 2).Value = "John";
        worksheet.Cell(4, 4).Value = "Smith";
        worksheet.Cell(4, 5).Value = "IT";

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;

        var rows = _codec.Read(stream);

        Assert.Equal(2, rows.Count);
        Assert.Equal(2, rows[0].RowNumber);
        Assert.Equal(4, rows[1].RowNumber);
    }

    [Fact]
    public void Read_MissingHeaders_ThrowsArgumentException()
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Employees");
        worksheet.Cell(1, 1).Value = "Employee Number";

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;

        var exception = Assert.Throws<ArgumentException>(
            () => _codec.Read(stream));

        Assert.Contains("missing required column", exception.Message);
    }

    [Fact]
    public void Read_InvalidWorkbook_ThrowsArgumentException()
    {
        using var stream = new MemoryStream([1, 2, 3, 4]);

        var exception = Assert.Throws<ArgumentException>(
            () => _codec.Read(stream));

        Assert.Contains("not a valid .xlsx", exception.Message);
    }
}
