using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Contracts;
using Organization.Application.Services.Employees;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Repositories;

namespace InventoryManagement.UnitTests.Organization;

public class EmployeeDepartmentVisibilityTests
{
    [Fact]
    public async Task GetVisibleAsync_SameDepartment_ReturnsDepartmentEmployees()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var department = new Department("IT", "Information Technology");
        var sameDepartmentEmployee = CreateEmployee("EMP-001", department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(sameDepartmentEmployee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateAccessContext(department.Id));

        // Act
        var employees = await service.GetVisibleAsync();

        // Assert
        var employee = Assert.Single(employees);
        Assert.Equal(sameDepartmentEmployee.Id, employee.Id);
    }

    [Fact]
    public async Task GetVisibleAsync_OtherDepartmentEmployees_AreExcluded()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var ownDepartment = new Department("IT", "Information Technology");
        var otherDepartment = new Department("HR", "Human Resources");

        var ownEmployee = CreateEmployee("EMP-001", ownDepartment.Id);
        var otherEmployee = CreateEmployee("EMP-002", otherDepartment.Id);

        dbContext.Departments.AddRange(ownDepartment, otherDepartment);
        dbContext.Employees.AddRange(ownEmployee, otherEmployee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateAccessContext(ownDepartment.Id));

        // Act
        var employees = await service.GetVisibleAsync();

        // Assert
        var employee = Assert.Single(employees);
        Assert.Equal(ownEmployee.Id, employee.Id);
        Assert.DoesNotContain(
            employees,
            item => item.Id == otherEmployee.Id);
    }

    [Fact]
    public async Task GetVisibleAsync_GlobalRead_ReturnsAllEmployees()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var ownDepartment = new Department("IT", "Information Technology");
        var otherDepartment = new Department("HR", "Human Resources");

        var ownEmployee = CreateEmployee("EMP-001", ownDepartment.Id);
        var otherEmployee = CreateEmployee("EMP-002", otherDepartment.Id);

        dbContext.Departments.AddRange(ownDepartment, otherDepartment);
        dbContext.Employees.AddRange(ownEmployee, otherEmployee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateAccessContext(
                ownDepartment.Id,
                AccessPermissions.DataGlobalRead));

        // Act
        var employees = await service.GetVisibleAsync();

        // Assert
        Assert.Equal(2, employees.Count);
        Assert.Contains(employees, item => item.Id == ownEmployee.Id);
        Assert.Contains(employees, item => item.Id == otherEmployee.Id);
    }

    [Fact]
    public async Task GetVisibleAsync_GlobalRead_DoesNotRequireDepartment()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var department = new Department("IT", "Information Technology");
        var employee = CreateEmployee("EMP-001", department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateAccessContext(
                departmentId: null,
                AccessPermissions.DataGlobalRead));

        // Act
        var employees = await service.GetVisibleAsync();

        // Assert
        Assert.Equal(employee.Id, Assert.Single(employees).Id);
    }

    [Fact]
    public async Task GetVisibleAsync_MissingAccessContext_ReturnsNoEmployees()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var department = new Department("IT", "Information Technology");
        var employee = CreateEmployee("EMP-001", department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext, accessContext: null);

        // Act
        var employees = await service.GetVisibleAsync();

        // Assert
        Assert.Empty(employees);
    }

    [Fact]
    public async Task GetVisibleAsync_NullDepartmentWithoutGlobalRead_ReturnsNoEmployees()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var department = new Department("IT", "Information Technology");
        var employee = CreateEmployee("EMP-001", department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateAccessContext(departmentId: null));

        // Act
        var employees = await service.GetVisibleAsync();

        // Assert
        Assert.Empty(employees);
    }

    [Fact]
    public async Task GetVisibleByIdAsync_SameDepartment_ReturnsEmployee()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var department = new Department("IT", "Information Technology");
        var employee = CreateEmployee("EMP-001", department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateAccessContext(department.Id));

        // Act
        var result = await service.GetVisibleByIdAsync(employee.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(employee.Id, result.Id);
    }

    [Fact]
    public async Task GetVisibleByIdAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var ownDepartment = new Department("IT", "Information Technology");
        var otherDepartment = new Department("HR", "Human Resources");

        var otherEmployee = CreateEmployee("EMP-002", otherDepartment.Id);

        dbContext.Departments.AddRange(ownDepartment, otherDepartment);
        dbContext.Employees.Add(otherEmployee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateAccessContext(ownDepartment.Id));

        // Act
        var result = await service.GetVisibleByIdAsync(otherEmployee.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetVisibleByIdAsync_GlobalRead_ReturnsCrossDepartmentEmployee()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var ownDepartment = new Department("IT", "Information Technology");
        var otherDepartment = new Department("HR", "Human Resources");

        var otherEmployee = CreateEmployee("EMP-002", otherDepartment.Id);

        dbContext.Departments.AddRange(ownDepartment, otherDepartment);
        dbContext.Employees.Add(otherEmployee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateAccessContext(
                ownDepartment.Id,
                AccessPermissions.DataGlobalRead));

        // Act
        var result = await service.GetVisibleByIdAsync(otherEmployee.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(otherEmployee.Id, result.Id);
    }

    [Fact]
    public async Task GetVisibleByIdAsync_MissingAccessContext_ReturnsNull()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var department = new Department("IT", "Information Technology");
        var employee = CreateEmployee("EMP-001", department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext, accessContext: null);

        // Act
        var result = await service.GetVisibleByIdAsync(employee.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetVisibleByIdAsync_NullDepartmentWithoutGlobalRead_ReturnsNull()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var department = new Department("IT", "Information Technology");
        var employee = CreateEmployee("EMP-001", department.Id);

        dbContext.Departments.Add(department);
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateAccessContext(departmentId: null));

        // Act
        var result = await service.GetVisibleByIdAsync(employee.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdsAsync_RemainsUnscopedForModuleDirectoryLookups()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var ownDepartment = new Department("IT", "Information Technology");
        var otherDepartment = new Department("HR", "Human Resources");

        var otherEmployee = CreateEmployee("EMP-002", otherDepartment.Id);

        dbContext.Departments.AddRange(ownDepartment, otherDepartment);
        dbContext.Employees.Add(otherEmployee);
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            CreateAccessContext(ownDepartment.Id));

        // Act
        var employees = await service.GetByIdsAsync([otherEmployee.Id]);

        // Assert
        Assert.Equal(otherEmployee.Id, Assert.Single(employees).Id);
    }

    private static EmployeeService CreateService(
        OrganizationDbContext dbContext,
        AccessContext? accessContext)
    {
        return new EmployeeService(
            new EmployeeRepository(dbContext),
            new FakeDepartmentRepository(),
            new FakePositionRepository(),
            new FakeUserAccountSynchronizer(),
            new FakeAccessContextProvider(accessContext));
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

    private static Employee CreateEmployee(
        string employeeNumber,
        Guid departmentId) =>
        new(employeeNumber, "Jane", "Doe", departmentId);

    private static OrganizationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase($"organization-visibility-{Guid.NewGuid()}")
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
        public Task InvalidateSessionsAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDepartmentRepository : IDepartmentRepository
    {
        public Task<IReadOnlyList<Department>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Department>>([]);
        }

        public Task<Department?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Department?>(null);
        }

        public Task<Department?> GetProcessingDepartmentAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Department?>(null);
        }

        public Task<IReadOnlyList<Department>>
            GetOtherProcessingDepartmentsAsync(
                Guid excludeId,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Department>>([]);
        }

        public Task<bool> ExistsByCodeAsync(
            string code,
            Guid? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task AddAsync(
            Department department,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FakePositionRepository : IPositionRepository
    {
        public Task<IReadOnlyList<Position>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Position>>([]);
        }

        public Task<Position?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Position?>(null);
        }

        public Task<bool> ExistsByCodeAsync(
            string code,
            Guid? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task AddAsync(
            Position position,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }
}
