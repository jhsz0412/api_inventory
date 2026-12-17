using BuildingBlocks.Application.Security;
using Organization.Application.Contracts;
using Organization.Application.Services.Employees;
using Organization.Domain.Entities;

namespace InventoryManagement.UnitTests.Organization;

public class EmployeeServiceStatusTests
{
    [Fact]
    public async Task SetStatusAsync_DeactivatesEmployeeAndInvalidatesSessions()
    {
        // Arrange
        var employeeRepository = new FakeEmployeeRepository();
        var synchronizer = new FakeUserAccountSynchronizer();
        var employee = CreateEmployee();
        employeeRepository.Employees.Add(employee);

        var service = CreateService(
            employeeRepository,
            synchronizer);

        // Act
        var result = await service.SetStatusAsync(
            employee.Id, isActive: false);

        // Assert
        Assert.True(result);
        Assert.False(employee.IsActive);
        Assert.Equal(
            [employee.Id],
            synchronizer.InvalidatedEmployeeIds);
    }

    [Fact]
    public async Task SetStatusAsync_AlreadyInactiveEmployee_StillInvalidatesSessions()
    {
        // Arrange
        var employeeRepository = new FakeEmployeeRepository();
        var synchronizer = new FakeUserAccountSynchronizer();
        var employee = CreateEmployee();
        employee.Deactivate();
        employeeRepository.Employees.Add(employee);

        var service = CreateService(
            employeeRepository,
            synchronizer);

        // Act
        var result = await service.SetStatusAsync(
            employee.Id, isActive: false);

        // Assert
        Assert.True(result);
        Assert.Equal(
            [employee.Id],
            synchronizer.InvalidatedEmployeeIds);
    }

    [Fact]
    public async Task SetStatusAsync_AlreadyActiveEmployee_DoesNotInvalidateSessions()
    {
        // Arrange
        var employeeRepository = new FakeEmployeeRepository();
        var synchronizer = new FakeUserAccountSynchronizer();
        var employee = CreateEmployee();
        employeeRepository.Employees.Add(employee);

        var service = CreateService(
            employeeRepository,
            synchronizer);

        // Act
        var result = await service.SetStatusAsync(
            employee.Id, isActive: true);

        // Assert
        Assert.True(result);
        Assert.Empty(synchronizer.InvalidatedEmployeeIds);
    }

    [Fact]
    public async Task SetStatusAsync_UnknownEmployee_ReturnsFalseWithoutInvalidation()
    {
        // Arrange
        var employeeRepository = new FakeEmployeeRepository();
        var synchronizer = new FakeUserAccountSynchronizer();

        var service = CreateService(
            employeeRepository,
            synchronizer);

        // Act
        var result = await service.SetStatusAsync(
            Guid.NewGuid(), isActive: false);

        // Assert
        Assert.False(result);
        Assert.Empty(synchronizer.InvalidatedEmployeeIds);
    }

    private static EmployeeService CreateService(
        FakeEmployeeRepository employeeRepository,
        FakeUserAccountSynchronizer synchronizer)
    {
        return new EmployeeService(
            employeeRepository,
            new FakeDepartmentRepository(),
            new FakePositionRepository(),
            synchronizer,
            new FakeAccessContextProvider());
    }

    private static Employee CreateEmployee() =>
        new("EMP-001", "Jane", "Doe", Guid.NewGuid());

    private sealed class FakeEmployeeRepository : IEmployeeRepository
    {
        public List<Employee> Employees { get; } = [];

        public Task<IReadOnlyList<Employee>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<Employee> employees = Employees;
            return Task.FromResult(employees);
        }

        public Task<IReadOnlyList<Employee>> GetByDepartmentAsync(
            Guid departmentId,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<Employee> employees = Employees
                .Where(employee => employee.DepartmentId == departmentId)
                .ToArray();

            return Task.FromResult(employees);
        }

        public Task<Employee?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Employees.FirstOrDefault(employee => employee.Id == id));
        }

        public Task<Employee?> GetByIdInDepartmentAsync(
            Guid id,
            Guid departmentId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Employees.FirstOrDefault(
                employee =>
                    employee.Id == id &&
                    employee.DepartmentId == departmentId));
        }

        public Task<IReadOnlyList<Employee>> GetByIdsAsync(
            IReadOnlyCollection<Guid> ids,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<Employee> employees = Employees
                .Where(employee => ids.Contains(employee.Id))
                .ToArray();

            return Task.FromResult(employees);
        }

        public Task<Employee?> GetByEmployeeNumberAsync(
            string employeeNumber,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Employees.FirstOrDefault(employee => string.Equals(
                    employee.EmployeeNumber,
                    employeeNumber,
                    StringComparison.OrdinalIgnoreCase)));
        }

        public Task<bool> ExistsByEmployeeNumberAsync(
            string employeeNumber,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Employees.Any(employee => string.Equals(
                employee.EmployeeNumber,
                employeeNumber,
                StringComparison.OrdinalIgnoreCase)));
        }

        public Task<IReadOnlyList<Employee>> GetByEmployeeNumbersAsync(
            IReadOnlyCollection<string> employeeNumbers,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<Employee> employees = Employees
                .Where(employee => employeeNumbers.Any(number =>
                    string.Equals(
                        employee.EmployeeNumber,
                        number,
                        StringComparison.OrdinalIgnoreCase)))
                .ToArray();

            return Task.FromResult(employees);
        }

        public Task AddAsync(
            Employee employee,
            CancellationToken cancellationToken = default)
        {
            Employees.Add(employee);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(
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
            return Task.FromResult<IReadOnlyList<Department>>(
                Array.Empty<Department>());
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
            return Task.FromResult<IReadOnlyList<Position>>(
                Array.Empty<Position>());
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

    private sealed class FakeAccessContextProvider : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<AccessContext?>(null);
        }
    }
}
