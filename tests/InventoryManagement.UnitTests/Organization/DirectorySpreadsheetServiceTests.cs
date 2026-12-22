using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Services.Groups;
using Organization.Application.Services.Directory;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Repositories;
using Organization.Infrastructure.Spreadsheets;
using Organization.Presentation.Controllers;

namespace InventoryManagement.UnitTests.Organization;

public class DirectorySpreadsheetServiceTests
{
    private readonly ClosedXmlDirectorySpreadsheetCodec _codec = new();

    [Theory]
    [InlineData(null, "all")]
    [InlineData(" Active ", "active")]
    [InlineData("inactive", "inactive")]
    public async Task GroupExport_FileNameIncludesStatusAndCurrentUtcDate(
        string? status,
        string expectedFilter)
    {
        await using var db = CreateDb();
        var controller = new GroupsController(new GroupService(new GroupRepository(db)));
        var before = DateTime.UtcNow;

        var result = await controller.Export(CreateService<Group>(db), null, status, default);

        var file = Assert.IsType<FileContentResult>(result);
        var after = DateTime.UtcNow;
        Assert.Contains(file.FileDownloadName, new[]
        {
            FormattableString.Invariant($"groups-{expectedFilter}-{before:MM-dd-yyyy}.xlsx"),
            FormattableString.Invariant($"groups-{expectedFilter}-{after:MM-dd-yyyy}.xlsx")
        });
    }

    [Fact]
    public async Task GroupImport_MatchesByCodeAndRoundTrips()
    {
        await using var db = CreateDb();
        var group = new Group("ADMIN", "Old name");
        var unchanged = new Group("SUPPORT", "Support");
        db.Groups.AddRange(group, unchanged);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService<Group>(db);
        using var workbook = new MemoryStream(_codec.Write("Groups",
        [
            new(2, " admin ", "Administration", "Inactive"),
            new(3, "support", "Support", "Active"),
            new(4, "ops", "Operations", null)
        ]));

        var result = await service.ImportAsync(workbook, default);

        Assert.Empty(result.Errors);
        Assert.Equal((3, 1, 1, 1),
            (result.TotalRows, result.Created, result.Updated, result.Unchanged));
        db.ChangeTracker.Clear();
        var updated = await db.Groups.FindAsync(group.Id);
        Assert.NotNull(updated);
        Assert.Equal("ADMIN", updated.Code);
        Assert.Equal("Administration", updated.Name);
        Assert.False(updated.IsActive);
        Assert.True(await db.Groups.AnyAsync(entry => entry.Code == "OPS" && entry.IsActive));

        using var export = new MemoryStream(await service.ExportAsync("ministr", "inactive", default));
        var row = Assert.Single(_codec.Read(export, "Groups"));
        Assert.Equal("ADMIN", row.Code);
        Assert.Equal("Inactive", row.Status);
        export.Position = 0;
        var roundTrip = await service.ImportAsync(export, default);
        Assert.Equal(1, roundTrip.Unchanged);
    }

    [Fact]
    public async Task DepartmentImport_RejectsWholeFileWhenProcessingDepartmentWouldBeDeactivated()
    {
        await using var db = CreateDb();
        var processing = new Department("PROC", "Processing");
        processing.DesignateAsProcessingDepartment();
        db.Departments.Add(processing);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        using var workbook = new MemoryStream(_codec.Write("Departments",
        [
            new(2, "FIN", "Finance", "Active"),
            new(3, "PROC", "Changed name", "Inactive")
        ]));

        var result = await CreateService<Department>(db).ImportAsync(workbook, default);

        var error = Assert.Single(result.Errors);
        Assert.Equal(3, error.RowNumber);
        Assert.Equal("Status", error.Column);
        Assert.Equal((0, 0, 0), (result.Created, result.Updated, result.Unchanged));
        Assert.False(db.ChangeTracker.HasChanges());
        var saved = await db.Departments.SingleAsync();
        Assert.Equal("Processing", saved.Name);
        Assert.True(saved.IsActive);
        Assert.True(saved.IsProcessingDepartment);
    }

    [Fact]
    public async Task PositionImport_ReportsDuplicateCodesAndInvalidFields()
    {
        await using var db = CreateDb();
        using var workbook = new MemoryStream(_codec.Write("Positions",
        [
            new(2, "DEV", "Developer", "Active"),
            new(3, "dev", null, "Unknown"),
            new(4, "QA", "Quality analyst", "Active")
        ]));

        var result = await CreateService<Position>(db).ImportAsync(workbook, default);

        Assert.Equal(
            [(2, "Code"), (3, "Code"), (3, "Name"), (3, "Status")],
            result.Errors.Select(error => (error.RowNumber, error.Column)).ToArray());
        Assert.Empty(await db.Positions.ToListAsync());
    }

    [Fact]
    public async Task PositionImport_BlankStatusPreservesExistingInactiveStatus()
    {
        await using var db = CreateDb();
        var position = new Position("Dev01", "Developer");
        position.Deactivate();
        db.Positions.Add(position);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        using var workbook = new MemoryStream(_codec.Write("Positions",
        [
            new(2, "DEV01", "Software developer", null),
            new(3, "Qa01", "Quality analyst", null)
        ]));

        var result = await CreateService<Position>(db).ImportAsync(workbook, default);

        Assert.Empty(result.Errors);
        Assert.Equal((1, 1), (result.Created, result.Updated));
        db.ChangeTracker.Clear();
        var saved = await db.Positions.FindAsync(position.Id);
        Assert.NotNull(saved);
        Assert.Equal("Dev01", saved.Code);
        Assert.Equal("Software developer", saved.Name);
        Assert.False(saved.IsActive);
        Assert.True(await db.Positions.AnyAsync(entry => entry.Code == "Qa01" && entry.IsActive));
    }

    [Fact]
    public async Task PositionImport_RejectsAWorkbookFromAnotherPage()
    {
        await using var db = CreateDb();
        using var workbook = new MemoryStream(CreateService<Group>(db).CreateTemplate());

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            CreateService<Position>(db).ImportAsync(workbook, default));
        Assert.Contains("Positions", exception.Message);
    }

    private DirectorySpreadsheetService<T> CreateService<T>(OrganizationDbContext db)
        where T : class, IOrganizationDirectoryEntry =>
        new(new DirectorySpreadsheetRepository<T>(db), _codec);

    private static OrganizationDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
}
