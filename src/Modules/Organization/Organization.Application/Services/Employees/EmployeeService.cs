
using BuildingBlocks.Application.Security;
using Organization.Application.Contracts;
using Organization.Application.DTOs.Employees;
using Organization.Domain.Entities;

namespace Organization.Application.Services.Employees;

public sealed class EmployeeService(
    IEmployeeRepository employeeRepository,
    IDepartmentRepository departmentRepository,
    IPositionRepository positionRepository,
    IEmployeeUserAccountSynchronizer userAccountSynchronizer,
    IAccessContextProvider accessContextProvider)
    : IEmployeeService
{
    public async Task<IReadOnlyList<EmployeeResponse>> GetVisibleAsync(
        CancellationToken cancellationToken = default)
    {
        var access = await accessContextProvider.GetAsync(cancellationToken);

        // A missing access context means the request must not see any
        // department-scoped data. It never means "see everything".
        if (access is null)
            return [];

        if (access.HasGlobalAccess)
        {
            var allEmployees = await employeeRepository.GetAllAsync(
                cancellationToken);

            return allEmployees.Select(MapToResponse).ToList();
        }

        if (access.DepartmentId is null)
            return [];

        var departmentEmployees = await employeeRepository.GetByDepartmentAsync(
            access.DepartmentId.Value,
            cancellationToken);

        return departmentEmployees.Select(MapToResponse).ToList();
    }

    public async Task<EmployeeResponse?> GetVisibleByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var access = await accessContextProvider.GetAsync(cancellationToken);

        if (access is null)
            return null;

        if (access.HasGlobalAccess)
        {
            var employee = await employeeRepository.GetByIdAsync(
                id, cancellationToken);

            return employee is null ? null : MapToResponse(employee);
        }

        if (access.DepartmentId is null)
            return null;

        var departmentEmployee =
            await employeeRepository.GetByIdInDepartmentAsync(
                id,
                access.DepartmentId.Value,
                cancellationToken);

        return departmentEmployee is null
            ? null
            : MapToResponse(departmentEmployee);
    }

    public async Task<IReadOnlyList<EmployeeResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var employees = await employeeRepository.GetAllAsync(
            cancellationToken);

        return employees.Select(MapToResponse).ToList();
    }

    public async Task<EmployeeResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var employee = await employeeRepository.GetByIdAsync(
            id, cancellationToken);

        return employee is null ? null : MapToResponse(employee);
    }

    public async Task<IReadOnlyList<EmployeeResponse>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        var employees = await employeeRepository.GetByIdsAsync(
            ids, cancellationToken);

        return employees.Select(MapToResponse).ToList();
    }

    public async Task<EmployeeResponse> CreateAsync(
        CreateEmployeeRequest request,
        CancellationToken cancellationToken = default)
    {
        var employeeNumber = request.EmployeeNumber?.Trim();

        if (string.IsNullOrWhiteSpace(employeeNumber))
            throw new ArgumentException(
                "Employee number is required.");

        if (await employeeRepository.ExistsByEmployeeNumberAsync(
                employeeNumber, cancellationToken))
        {
            throw new InvalidOperationException(
                $"Employee number '{employeeNumber}' already exists.");
        }

        await ValidateOrganizationReferencesAsync(
            request.DepartmentId,
            request.PositionId,
            cancellationToken);

        var employee = new Employee(
            employeeNumber,
            request.FirstName,
            request.LastName,
            request.DepartmentId,
            request.PositionId,
            request.MiddleName,
            request.WorkEmail,
            request.ContactNumber);

        await employeeRepository.AddAsync(
            employee, cancellationToken);

        await employeeRepository.SaveChangesAsync(
            cancellationToken);

        return MapToResponse(employee);
    }

    public async Task<EmployeeResponse?> UpdateAsync(
        Guid id,
        UpdateEmployeeRequest request,
        CancellationToken cancellationToken = default)
    {
        var employee = await employeeRepository.GetByIdAsync(
            id, cancellationToken);

        if (employee is null)
            return null;

        await ValidateOrganizationReferencesAsync(
            request.DepartmentId,
            request.PositionId,
            cancellationToken);

        employee.UpdateDetails(
            request.FirstName,
            request.LastName,
            request.DepartmentId,
            request.PositionId,
            request.MiddleName,
            request.WorkEmail,
            request.ContactNumber);

        await employeeRepository.SaveChangesAsync(
            cancellationToken);

        return MapToResponse(employee);
    }

    public async Task<bool> SetStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        var employee = await employeeRepository.GetByIdAsync(
            id, cancellationToken);

        if (employee is null)
            return false;

        if (employee.IsActive == isActive)
        {
            if (!isActive)
            {
                // Re-run invalidation so a retry after a failed invalidation
                // still revokes previously issued sessions.
                await userAccountSynchronizer.InvalidateSessionsAsync(
                    id, cancellationToken);
            }

            return true;
        }

        if (isActive)
            employee.Activate();
        else
            employee.Deactivate();

        await employeeRepository.SaveChangesAsync(
            cancellationToken);

        // The employee record stays the source of truth for employment status.
        // The linked account is preserved, but its existing sessions must stop
        // working until the employee is active again.
        await userAccountSynchronizer.InvalidateSessionsAsync(
            id, cancellationToken);

        return true;
    }

    private async Task ValidateOrganizationReferencesAsync(
        Guid departmentId,
        Guid? positionId,
        CancellationToken cancellationToken)
    {
        var department = await departmentRepository.GetByIdAsync(
            departmentId, cancellationToken);

        if (department is null)
            throw new ArgumentException(
                "The selected department does not exist.");

        if (!department.IsActive)
            throw new InvalidOperationException(
                "The selected department is inactive.");

        if (positionId.HasValue)
        {
            var position = await positionRepository.GetByIdAsync(
                positionId.Value, cancellationToken);

            if (position is null)
                throw new ArgumentException(
                    "The selected position does not exist.");

            if (!position.IsActive)
                throw new InvalidOperationException(
                    "The selected position is inactive.");
        }
    }

    private static EmployeeResponse MapToResponse(Employee employee) =>
        new(
            employee.Id,
            employee.EmployeeNumber,
            employee.FirstName,
            employee.LastName,
            employee.MiddleName,
            employee.WorkEmail,
            employee.ContactNumber,
            employee.DepartmentId,
            employee.PositionId,
            employee.IsActive,
            employee.CreatedAtUtc);
}
