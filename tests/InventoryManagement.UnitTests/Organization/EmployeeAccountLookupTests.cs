using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Organization;

public class EmployeeAccountLookupTests
{
    [Fact]
    public async Task GetActiveDepartmentIdAsync_ActiveEmployeeAndDepartment_ReturnsId()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var department = new Department("IT", "Information Technology");
        var employee = CreateEmployee(department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var lookup = new EmployeeAccountLookup(dbContext);

        // Act
        var departmentId = await lookup.GetActiveDepartmentIdAsync(
            employee.Id);

        // Assert
        Assert.Equal(department.Id, departmentId);
    }

    [Fact]
    public async Task GetActiveDepartmentIdAsync_InactiveEmployee_ReturnsNull()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var department = new Department("IT", "Information Technology");
        var employee = CreateEmployee(department.Id);
        employee.Deactivate();

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var lookup = new EmployeeAccountLookup(dbContext);

        // Act
        var departmentId = await lookup.GetActiveDepartmentIdAsync(
            employee.Id);

        // Assert
        Assert.Null(departmentId);
    }

    [Fact]
    public async Task GetActiveDepartmentIdAsync_InactiveDepartment_ReturnsNull()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var department = new Department("IT", "Information Technology");
        department.Deactivate();
        var employee = CreateEmployee(department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var lookup = new EmployeeAccountLookup(dbContext);

        // Act
        var departmentId = await lookup.GetActiveDepartmentIdAsync(
            employee.Id);

        // Assert
        Assert.Null(departmentId);
    }

    [Fact]
    public async Task GetActiveDepartmentIdAsync_MissingEmployee_ReturnsNull()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var lookup = new EmployeeAccountLookup(dbContext);

        // Act
        var departmentId = await lookup.GetActiveDepartmentIdAsync(
            Guid.NewGuid());

        // Assert
        Assert.Null(departmentId);
    }

    [Fact]
    public async Task GetActiveDepartmentIdAsync_MissingDepartment_ReturnsNull()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var employee = CreateEmployee(Guid.NewGuid());

        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var lookup = new EmployeeAccountLookup(dbContext);

        // Act
        var departmentId = await lookup.GetActiveDepartmentIdAsync(
            employee.Id);

        // Assert
        Assert.Null(departmentId);
    }

    private static Employee CreateEmployee(Guid departmentId) =>
        new(
            "EMP-001",
            "Jane",
            "Doe",
            departmentId);

    private static OrganizationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase($"organization-{Guid.NewGuid()}")
            .Options;

        return new OrganizationDbContext(options);
    }
}
