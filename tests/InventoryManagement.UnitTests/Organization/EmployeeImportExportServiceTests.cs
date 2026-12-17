using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Contracts;
using Organization.Application.DTOs.Employees;
using Organization.Application.Services.Employees;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Repositories;
using Organization.Infrastructure.Spreadsheets;

namespace InventoryManagement.UnitTests.Organization;

public class EmployeeImportExportServiceTests
{
    [Fact]
    public async Task ExportAsync_GlobalRead_IncludesEmployeesWithCodes()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        var position = new Position("DEV", "Developer");
        var employee = new Employee(
            "EMP-001",
            "Jane",
            "Doe",
            department.Id,
            position.Id,
            "Middle",
            "jane@example.com",
            "09123456789");

        dbContext.Departments.Add(department);
        dbContext.Positions.Add(position);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        // Act
        var content = await service.ExportAsync();

        // Assert
        using var stream = new MemoryStream(content);
        var rows = new ClosedXmlEmployeeSpreadsheetCodec().Read(stream);

        var row = Assert.Single(rows);
        Assert.Equal("EMP-001", row.EmployeeNumber);
        Assert.Equal("Jane", row.FirstName);
        Assert.Equal("Middle", row.MiddleName);
        Assert.Equal("Doe", row.LastName);
        Assert.Equal("IT", row.DepartmentCode);
        Assert.Equal("DEV", row.PositionCode);
        Assert.Equal("jane@example.com", row.WorkEmail);
        Assert.Equal("09123456789", row.ContactNumber);
        Assert.Equal("Active", row.Status);
    }

    [Fact]
    public async Task ExportAsync_DepartmentScoped_ExportsOnlyOwnDepartment()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var ownDepartment = new Department("IT", "Information Technology");
        var otherDepartment = new Department("HR", "Human Resources");

        dbContext.Departments.AddRange(ownDepartment, otherDepartment);
        dbContext.Employees.AddRange(
            new Employee("EMP-001", "Jane", "Doe", ownDepartment.Id),
            new Employee("EMP-002", "John", "Smith", otherDepartment.Id));
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(ownDepartment.Id));

        // Act
        var content = await service.ExportAsync();

        // Assert
        using var stream = new MemoryStream(content);
        var rows = new ClosedXmlEmployeeSpreadsheetCodec().Read(stream);

        var row = Assert.Single(rows);
        Assert.Equal("EMP-001", row.EmployeeNumber);
    }

    [Fact]
    public async Task ExportAsync_MissingAccessContext_ReturnsEmptyWorkbook()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        dbContext.Departments.Add(department);
        dbContext.Employees.Add(
            new Employee("EMP-001", "Jane", "Doe", department.Id));
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            accessContext: null);

        // Act
        var content = await service.ExportAsync();

        // Assert
        using var stream = new MemoryStream(content);
        Assert.Empty(new ClosedXmlEmployeeSpreadsheetCodec().Read(stream));
    }

    [Fact]
    public async Task ExportAsync_StatusFilter_ExportsOnlyMatchingStatus()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        var inactiveEmployee = new Employee(
            "EMP-002",
            "John",
            "Smith",
            department.Id);
        inactiveEmployee.Deactivate();

        dbContext.Departments.Add(department);
        dbContext.Employees.AddRange(
            new Employee("EMP-001", "Jane", "Doe", department.Id),
            inactiveEmployee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        // Act
        var activeContent = await service.ExportAsync(
            new EmployeeExportFilter(Status: "active"));
        var inactiveContent = await service.ExportAsync(
            new EmployeeExportFilter(Status: "inactive"));

        // Assert
        using var activeStream = new MemoryStream(activeContent);
        var activeRows = new ClosedXmlEmployeeSpreadsheetCodec()
            .Read(activeStream);
        Assert.Equal("EMP-001", Assert.Single(activeRows).EmployeeNumber);

        using var inactiveStream = new MemoryStream(inactiveContent);
        var inactiveRows = new ClosedXmlEmployeeSpreadsheetCodec()
            .Read(inactiveStream);
        Assert.Equal("EMP-002", Assert.Single(inactiveRows).EmployeeNumber);
    }

    [Fact]
    public async Task ExportAsync_SearchFilter_MatchesNumberAndNameParts()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        dbContext.Departments.Add(department);
        dbContext.Employees.AddRange(
            new Employee(
                "EMP-001",
                "Jane",
                "Doe",
                department.Id,
                middleName: "Middle"),
            new Employee("EMP-002", "John", "Smith", department.Id),
            new Employee("EMP-003", "Maria", "Santos", department.Id));
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        // Act
        var numberContent = await service.ExportAsync(
            new EmployeeExportFilter(Search: "emp-002"));
        var nameContent = await service.ExportAsync(
            new EmployeeExportFilter(Search: "jane middle"));
        var middleContent = await service.ExportAsync(
            new EmployeeExportFilter(Search: "middle"));

        // Assert
        Assert.Equal(
            "EMP-002",
            Assert.Single(ReadRows(numberContent)).EmployeeNumber);
        Assert.Equal(
            "EMP-001",
            Assert.Single(ReadRows(nameContent)).EmployeeNumber);
        Assert.Equal(
            "EMP-001",
            Assert.Single(ReadRows(middleContent)).EmployeeNumber);
    }

    [Fact]
    public async Task ExportAsync_DepartmentFilter_ExportsOnlySelectedDepartment()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var itDepartment = new Department("IT", "Information Technology");
        var hrDepartment = new Department("HR", "Human Resources");
        dbContext.Departments.AddRange(itDepartment, hrDepartment);
        dbContext.Employees.AddRange(
            new Employee("EMP-001", "Jane", "Doe", itDepartment.Id),
            new Employee("EMP-002", "John", "Smith", hrDepartment.Id));
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        // Act
        var content = await service.ExportAsync(
            new EmployeeExportFilter(DepartmentId: hrDepartment.Id));

        // Assert
        Assert.Equal(
            "EMP-002",
            Assert.Single(ReadRows(content)).EmployeeNumber);
    }

    [Fact]
    public async Task ExportAsync_CombinedFilters_AppliesAllFilters()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var itDepartment = new Department("IT", "Information Technology");
        var hrDepartment = new Department("HR", "Human Resources");
        var inactiveItEmployee = new Employee(
            "EMP-003",
            "Jane",
            "Doe",
            itDepartment.Id);
        inactiveItEmployee.Deactivate();

        dbContext.Departments.AddRange(itDepartment, hrDepartment);
        dbContext.Employees.AddRange(
            new Employee("EMP-001", "Jane", "Doe", itDepartment.Id),
            new Employee("EMP-002", "Jane", "Smith", hrDepartment.Id),
            inactiveItEmployee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        // Act
        var content = await service.ExportAsync(
            new EmployeeExportFilter(
                Search: "jane",
                Status: "active",
                DepartmentId: itDepartment.Id));

        // Assert
        Assert.Equal(
            "EMP-001",
            Assert.Single(ReadRows(content)).EmployeeNumber);
    }

    [Fact]
    public async Task ExportAsync_DepartmentScoped_OtherDepartmentFilterReturnsEmpty()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var ownDepartment = new Department("IT", "Information Technology");
        var otherDepartment = new Department("HR", "Human Resources");
        dbContext.Departments.AddRange(ownDepartment, otherDepartment);
        dbContext.Employees.AddRange(
            new Employee("EMP-001", "Jane", "Doe", ownDepartment.Id),
            new Employee("EMP-002", "John", "Smith", otherDepartment.Id));
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(ownDepartment.Id));

        // Act
        var content = await service.ExportAsync(
            new EmployeeExportFilter(DepartmentId: otherDepartment.Id));

        // Assert
        Assert.Empty(ReadRows(content));
    }

    [Fact]
    public async Task ExportAsync_InvalidStatusFilter_ThrowsArgumentException()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.ExportAsync(
                new EmployeeExportFilter(Status: "archived")));

        Assert.Contains("Status filter", exception.Message);
    }

    [Fact]
    public async Task CreateTemplateAsync_ReturnsHeaderOnlyWorkbook()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        var content = await service.CreateTemplateAsync();

        using var stream = new MemoryStream(content);
        Assert.Empty(new ClosedXmlEmployeeSpreadsheetCodec().Read(stream));
    }

    [Fact]
    public async Task ImportAsync_ValidRows_CreatesAndUpdatesEmployees()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        var position = new Position("DEV", "Developer");
        var existing = new Employee(
            "EMP-001",
            "Jane",
            "Doe",
            department.Id,
            position.Id,
            workEmail: "old@example.com");

        dbContext.Departments.Add(department);
        dbContext.Positions.Add(position);
        dbContext.Employees.Add(existing);
        await dbContext.SaveChangesAsync();

        var synchronizer = new FakeUserAccountSynchronizer();
        var service = CreateService(
            dbContext,
            synchronizer,
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        using var stream = BuildWorkbook(
            new EmployeeSpreadsheetRow(
                "EMP-001",
                "Jane",
                "Middle",
                "Doe",
                "IT",
                "DEV",
                "new@example.com",
                "09123456789",
                "Active"),
            new EmployeeSpreadsheetRow(
                "EMP-002",
                "John",
                null,
                "Smith",
                "IT",
                null,
                null,
                null,
                ""));

        // Act
        var result = await service.ImportAsync(stream);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(2, result.TotalRows);
        Assert.Equal(1, result.Created);
        Assert.Equal(1, result.Updated);
        Assert.Equal(0, result.Unchanged);
        Assert.Empty(synchronizer.InvalidatedEmployeeIds);

        var employees = await dbContext.Employees
            .OrderBy(employee => employee.EmployeeNumber)
            .ToListAsync();

        Assert.Equal(2, employees.Count);

        var updated = employees[0];
        Assert.Equal("EMP-001", updated.EmployeeNumber);
        Assert.Equal("Middle", updated.MiddleName);
        Assert.Equal("new@example.com", updated.WorkEmail);
        Assert.Equal("09123456789", updated.ContactNumber);
        Assert.Equal(position.Id, updated.PositionId);
        Assert.True(updated.IsActive);

        var created = employees[1];
        Assert.Equal("EMP-002", created.EmployeeNumber);
        Assert.Equal("John", created.FirstName);
        Assert.Equal("Smith", created.LastName);
        Assert.Equal(department.Id, created.DepartmentId);
        Assert.Null(created.PositionId);
        Assert.True(created.IsActive);
    }

    [Fact]
    public async Task ImportAsync_UnchangedRow_ReportsUnchanged()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        var position = new Position("DEV", "Developer");
        var existing = new Employee(
            "EMP-001",
            "Jane",
            "Doe",
            department.Id,
            position.Id,
            "Middle",
            "jane@example.com",
            "09123456789");

        dbContext.Departments.Add(department);
        dbContext.Positions.Add(position);
        dbContext.Employees.Add(existing);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        using var stream = BuildWorkbook(
            new EmployeeSpreadsheetRow(
                "EMP-001",
                "Jane",
                "Middle",
                "Doe",
                "IT",
                "DEV",
                "jane@example.com",
                "09123456789",
                "Active"));

        // Act
        var result = await service.ImportAsync(stream);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(0, result.Created);
        Assert.Equal(0, result.Updated);
        Assert.Equal(1, result.Unchanged);
    }

    [Fact]
    public async Task ImportAsync_DeactivatesExistingEmployee_AndInvalidatesSessions()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        var existing = new Employee("EMP-001", "Jane", "Doe", department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(existing);
        await dbContext.SaveChangesAsync();

        var synchronizer = new FakeUserAccountSynchronizer();
        var service = CreateService(
            dbContext,
            synchronizer,
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        using var stream = BuildWorkbook(
            new EmployeeSpreadsheetRow(
                "EMP-001",
                "Jane",
                null,
                "Doe",
                "IT",
                null,
                null,
                null,
                "Inactive"));

        // Act
        var result = await service.ImportAsync(stream);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Updated);
        Assert.False(existing.IsActive);
        Assert.Equal([existing.Id], synchronizer.InvalidatedEmployeeIds);
    }

    [Fact]
    public async Task ImportAsync_CreatesInactiveEmployee_WithoutInvalidatingSessions()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync();

        var synchronizer = new FakeUserAccountSynchronizer();
        var service = CreateService(
            dbContext,
            synchronizer,
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        using var stream = BuildWorkbook(
            new EmployeeSpreadsheetRow(
                "EMP-001",
                "Jane",
                null,
                "Doe",
                "IT",
                null,
                null,
                null,
                "Inactive"));

        // Act
        var result = await service.ImportAsync(stream);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Created);

        var employee = await dbContext.Employees.SingleAsync();
        Assert.False(employee.IsActive);
        Assert.Empty(synchronizer.InvalidatedEmployeeIds);
    }

    [Fact]
    public async Task ImportAsync_InvalidRows_ImportsNothingAndReturnsErrors()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        var existing = new Employee("EMP-001", "Jane", "Doe", department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(existing);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        using var stream = BuildWorkbook(
            new EmployeeSpreadsheetRow(
                "EMP-002",
                "Valid",
                null,
                "Employee",
                "IT",
                null,
                null,
                null,
                "Active"),
            new EmployeeSpreadsheetRow(
                "EMP-003",
                "",
                null,
                "Broken",
                "NOPE",
                null,
                "not-an-email",
                null,
                "Maybe"));

        // Act
        var result = await service.ImportAsync(stream);

        // Assert
        Assert.Equal(2, result.TotalRows);
        Assert.Equal(0, result.Created);
        Assert.Equal(0, result.Updated);
        Assert.Equal(0, result.Unchanged);
        Assert.NotEmpty(result.Errors);

        Assert.Contains(result.Errors, error =>
            error.RowNumber == 3 &&
            error.Column == "First Name");
        Assert.Contains(result.Errors, error =>
            error.RowNumber == 3 &&
            error.Column == "Department Code");
        Assert.Contains(result.Errors, error =>
            error.RowNumber == 3 &&
            error.Column == "Work Email");
        Assert.Contains(result.Errors, error =>
            error.RowNumber == 3 &&
            error.Column == "Status");

        var employees = await dbContext.Employees.ToListAsync();
        Assert.Equal("EMP-001", Assert.Single(employees).EmployeeNumber);
    }

    [Fact]
    public async Task ImportAsync_DuplicateEmployeeNumbers_ReturnsErrorsForDuplicates()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        using var stream = BuildWorkbook(
            new EmployeeSpreadsheetRow(
                "EMP-001",
                "Jane",
                null,
                "Doe",
                "IT",
                null,
                null,
                null,
                "Active"),
            new EmployeeSpreadsheetRow(
                "emp-001",
                "John",
                null,
                "Smith",
                "IT",
                null,
                null,
                null,
                "Active"));

        // Act
        var result = await service.ImportAsync(stream);

        // Assert
        Assert.Equal(0, result.Created);
        Assert.Equal(2, result.Errors.Count(error =>
            error.Column == "Employee Number" &&
            error.Message.Contains("more than once")));
        Assert.Empty(await dbContext.Employees.ToListAsync());
    }

    [Fact]
    public async Task ImportAsync_DepartmentScoped_RejectsOtherDepartmentRows()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var ownDepartment = new Department("IT", "Information Technology");
        var otherDepartment = new Department("HR", "Human Resources");
        dbContext.Departments.AddRange(ownDepartment, otherDepartment);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(ownDepartment.Id));

        using var stream = BuildWorkbook(
            new EmployeeSpreadsheetRow(
                "EMP-001",
                "Jane",
                null,
                "Doe",
                "HR",
                null,
                null,
                null,
                "Active"));

        // Act
        var result = await service.ImportAsync(stream);

        // Assert
        Assert.Equal(0, result.Created);
        Assert.Contains(result.Errors, error =>
            error.Column == "Department Code" &&
            error.Message.Contains("own department"));
        Assert.Empty(await dbContext.Employees.ToListAsync());
    }

    [Fact]
    public async Task ImportAsync_DepartmentScoped_RejectsEmployeesFromOtherDepartment()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var ownDepartment = new Department("IT", "Information Technology");
        var otherDepartment = new Department("HR", "Human Resources");
        var otherEmployee = new Employee(
            "EMP-001",
            "Jane",
            "Doe",
            otherDepartment.Id);

        dbContext.Departments.AddRange(ownDepartment, otherDepartment);
        dbContext.Employees.Add(otherEmployee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(ownDepartment.Id));

        using var stream = BuildWorkbook(
            new EmployeeSpreadsheetRow(
                "EMP-001",
                "Jane",
                null,
                "Doe",
                "IT",
                null,
                null,
                null,
                "Active"));

        // Act
        var result = await service.ImportAsync(stream);

        // Assert
        Assert.Equal(0, result.Updated);
        Assert.Contains(result.Errors, error =>
            error.Column == "Employee Number" &&
            error.Message.Contains("another department"));

        var reloaded = await dbContext.Employees.SingleAsync();
        Assert.Equal(otherDepartment.Id, reloaded.DepartmentId);
    }

    [Fact]
    public async Task ImportAsync_MissingAccessContext_ThrowsUnauthorizedAccessException()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            accessContext: null);

        using var stream = BuildWorkbook();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.ImportAsync(stream));
    }

    [Fact]
    public async Task ImportAsync_NullDepartmentWithoutGlobalRead_ThrowsUnauthorizedAccessException()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(departmentId: null));

        using var stream = BuildWorkbook();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.ImportAsync(stream));
    }

    [Fact]
    public async Task ImportAsync_EmptySheet_ThrowsArgumentException()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        using var stream = BuildWorkbook();

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.ImportAsync(stream));

        Assert.Contains("does not contain any employee rows", exception.Message);
    }

    [Fact]
    public async Task ImportAsync_ExistingEmployeeInInactiveDepartment_KeepsExistingReference()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        department.Deactivate();
        var existing = new Employee("EMP-001", "Jane", "Doe", department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(existing);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        using var stream = BuildWorkbook(
            new EmployeeSpreadsheetRow(
                "EMP-001",
                "Jane",
                null,
                "Doe",
                "IT",
                null,
                null,
                null,
                "Active"));

        // Act
        var result = await service.ImportAsync(stream);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Unchanged);
    }

    [Fact]
    public async Task ImportAsync_NewEmployeeWithInactiveDepartment_ReturnsError()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var department = new Department("IT", "Information Technology");
        department.Deactivate();
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeUserAccountSynchronizer(),
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        using var stream = BuildWorkbook(
            new EmployeeSpreadsheetRow(
                "EMP-001",
                "Jane",
                null,
                "Doe",
                "IT",
                null,
                null,
                null,
                "Active"));

        // Act
        var result = await service.ImportAsync(stream);

        // Assert
        Assert.Equal(0, result.Created);
        Assert.Contains(result.Errors, error =>
            error.Column == "Department Code" &&
            error.Message.Contains("inactive"));
    }

    private static EmployeeImportExportService CreateService(
        OrganizationDbContext dbContext,
        FakeUserAccountSynchronizer synchronizer,
        AccessContext? accessContext)
    {
        return new EmployeeImportExportService(
            new EmployeeRepository(dbContext),
            new DepartmentRepository(dbContext),
            new PositionRepository(dbContext),
            synchronizer,
            new FakeAccessContextProvider(accessContext),
            new ClosedXmlEmployeeSpreadsheetCodec());
    }

    private static IReadOnlyList<EmployeeImportRow> ReadRows(byte[] content)
    {
        using var stream = new MemoryStream(content);
        return new ClosedXmlEmployeeSpreadsheetCodec().Read(stream);
    }

    private static Stream BuildWorkbook(
        params EmployeeSpreadsheetRow[] rows)
    {
        var stream = new MemoryStream();
        new ClosedXmlEmployeeSpreadsheetCodec().Write(stream, rows);
        stream.Position = 0;
        return stream;
    }

    private static AccessContext CreateAccessContext(
        Guid? departmentId,
        params string[] permissions)
    {
        return new AccessContext(
            Guid.NewGuid(),
            Guid.NewGuid(),
            departmentId,
            permissions);
    }

    private static OrganizationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(
                $"organization-import-export-{Guid.NewGuid()}")
            .Options;

        return new OrganizationDbContext(options);
    }

    private sealed class FakeAccessContextProvider(AccessContext? accessContext)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(accessContext);
        }
    }

    private sealed class FakeUserAccountSynchronizer
        : IEmployeeUserAccountSynchronizer
    {
        public List<Guid> InvalidatedEmployeeIds { get; } = [];

        public Task InvalidateSessionsAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            InvalidatedEmployeeIds.Add(employeeId);
            return Task.CompletedTask;
        }
    }
}
