using BuildingBlocks.Application.Security;
using Organization.Application.Contracts;
using Organization.Application.DTOs.Employees;
using Organization.Domain.Entities;
using System.Text.RegularExpressions;

namespace Organization.Application.Services.Employees;

public sealed class EmployeeImportExportService(
    IEmployeeRepository employeeRepository,
    IDepartmentRepository departmentRepository,
    IPositionRepository positionRepository,
    IEmployeeUserAccountSynchronizer userAccountSynchronizer,
    IAccessContextProvider accessContextProvider,
    IEmployeeSpreadsheetCodec spreadsheetCodec)
    : IEmployeeImportExportService
{
    private const int MaxEmployeeNumberLength = 50;
    private const int MaxNameLength = 100;
    private const int MaxEmailLength = 256;
    private const int MaxContactNumberLength = 30;

    private static readonly Regex EmailPattern = new(
        @"^[^\s@]+@[^\s@]+\.[^\s@]+$",
        RegexOptions.Compiled);

    public async Task<byte[]> ExportAsync(
        EmployeeExportFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        var isActiveFilter = ParseStatusFilter(filter?.Status);

        var access = await accessContextProvider.GetAsync(cancellationToken);

        IReadOnlyList<Employee> employees;

        if (access is null)
        {
            employees = [];
        }
        else if (access.HasGlobalAccess)
        {
            employees = await employeeRepository.GetAllAsync(cancellationToken);
        }
        else if (access.DepartmentId is null)
        {
            employees = [];
        }
        else
        {
            employees = await employeeRepository.GetByDepartmentAsync(
                access.DepartmentId.Value,
                cancellationToken);
        }

        var departments = await departmentRepository.GetAllAsync(
            cancellationToken);
        var positions = await positionRepository.GetAllAsync(
            cancellationToken);

        var departmentCodes = departments.ToDictionary(
            department => department.Id,
            department => department.Code);
        var positionCodes = positions.ToDictionary(
            position => position.Id,
            position => position.Code);

        var searchTerm = Normalize(filter?.Search);

        var rows = employees
            .Where(employee =>
                MatchesStatus(employee, isActiveFilter) &&
                MatchesDepartment(employee, filter?.DepartmentId) &&
                MatchesSearch(employee, searchTerm))
            .Select(employee => new EmployeeSpreadsheetRow(
                employee.EmployeeNumber,
                employee.FirstName,
                employee.MiddleName,
                employee.LastName,
                departmentCodes.GetValueOrDefault(employee.DepartmentId)
                    ?? string.Empty,
                employee.PositionId.HasValue
                    ? positionCodes.GetValueOrDefault(employee.PositionId.Value)
                    : null,
                employee.WorkEmail,
                employee.ContactNumber,
                employee.IsActive ? "Active" : "Inactive"))
            .ToList();

        return WriteWorkbook(rows);
    }

    public Task<byte[]> CreateTemplateAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(WriteWorkbook([]));
    }

    public async Task<EmployeeImportResult> ImportAsync(
        Stream fileStream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileStream);

        var access = await accessContextProvider.GetAsync(cancellationToken);

        // A missing access context or a missing department without global
        // access is a denial, never unrestricted access.
        if (access is null ||
            (!access.HasGlobalAccess && access.DepartmentId is null))
        {
            throw new UnauthorizedAccessException(
                "You do not have access to import employees.");
        }

        var rows = spreadsheetCodec.Read(fileStream);

        if (rows.Count == 0)
        {
            throw new ArgumentException(
                "The sheet does not contain any employee rows.");
        }

        var departments = await departmentRepository.GetAllAsync(
            cancellationToken);
        var positions = await positionRepository.GetAllAsync(
            cancellationToken);

        var departmentsByCode = departments
            .GroupBy(
                department => department.Code,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First(),
                StringComparer.OrdinalIgnoreCase);

        var positionsByCode = positions
            .GroupBy(
                position => position.Code,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First(),
                StringComparer.OrdinalIgnoreCase);

        var duplicateNumbers = rows
            .Select(row => Normalize(row.EmployeeNumber))
            .Where(number => number is not null)
            .Select(number => number!)
            .GroupBy(number => number, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var requestedNumbers = rows
            .Select(row => Normalize(row.EmployeeNumber))
            .Where(number => number is not null)
            .Select(number => number!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var existingEmployees = await employeeRepository
            .GetByEmployeeNumbersAsync(
                requestedNumbers,
                cancellationToken);

        var employeesByNumber = existingEmployees
            .GroupBy(
                employee => employee.EmployeeNumber,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First(),
                StringComparer.OrdinalIgnoreCase);

        var errors = new List<EmployeeImportError>();
        var validatedRows = new List<ValidatedRow>();

        foreach (var row in rows)
        {
            var errorCountBefore = errors.Count;

            var employeeNumber = Normalize(row.EmployeeNumber);

            if (employeeNumber is null)
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Employee Number",
                    "Employee number is required."));
            }
            else if (employeeNumber.Length > MaxEmployeeNumberLength)
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Employee Number",
                    $"Employee number must not exceed " +
                    $"{MaxEmployeeNumberLength} characters."));
            }
            else if (duplicateNumbers.Contains(employeeNumber))
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Employee Number",
                    "Employee number appears more than once in the file."));
            }

            var firstName = Normalize(row.FirstName);

            if (firstName is null)
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "First Name",
                    "First name is required."));
            }
            else if (firstName.Length > MaxNameLength)
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "First Name",
                    $"First name must not exceed {MaxNameLength} characters."));
            }

            var middleName = Normalize(row.MiddleName);

            if (middleName is { Length: > MaxNameLength })
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Middle Name",
                    $"Middle name must not exceed {MaxNameLength} characters."));
            }

            var lastName = Normalize(row.LastName);

            if (lastName is null)
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Last Name",
                    "Last name is required."));
            }
            else if (lastName.Length > MaxNameLength)
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Last Name",
                    $"Last name must not exceed {MaxNameLength} characters."));
            }

            var workEmail = Normalize(row.WorkEmail);

            if (workEmail is not null)
            {
                if (workEmail.Length > MaxEmailLength)
                {
                    errors.Add(new EmployeeImportError(
                        row.RowNumber,
                        "Work Email",
                        $"Work email must not exceed " +
                        $"{MaxEmailLength} characters."));
                }
                else if (!EmailPattern.IsMatch(workEmail))
                {
                    errors.Add(new EmployeeImportError(
                        row.RowNumber,
                        "Work Email",
                        "Enter a valid work email address."));
                }
            }

            var contactNumber = Normalize(row.ContactNumber);

            if (contactNumber is { Length: > MaxContactNumberLength })
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Contact Number",
                    $"Contact number must not exceed " +
                    $"{MaxContactNumberLength} characters."));
            }

            Employee? existing = null;

            if (employeeNumber is not null &&
                !duplicateNumbers.Contains(employeeNumber))
            {
                employeesByNumber.TryGetValue(employeeNumber, out existing);
            }

            var departmentCode = Normalize(row.DepartmentCode);
            Department? department = null;

            if (departmentCode is null)
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Department Code",
                    "Department code is required."));
            }
            else if (!departmentsByCode.TryGetValue(
                         departmentCode,
                         out department))
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Department Code",
                    $"Department code '{departmentCode}' does not exist."));
                department = null;
            }
            else if (!access.HasGlobalAccess &&
                     department.Id != access.DepartmentId!.Value)
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Department Code",
                    "You can only import employees in your own department."));
            }
            else if (!department.IsActive &&
                     (existing is null ||
                      existing.DepartmentId != department.Id))
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Department Code",
                    $"Department '{department.Code}' is inactive."));
            }

            if (!access.HasGlobalAccess &&
                existing is not null &&
                existing.DepartmentId != access.DepartmentId!.Value)
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Employee Number",
                    "This employee belongs to another department."));
            }

            var positionCode = Normalize(row.PositionCode);
            Position? position = null;

            if (positionCode is not null)
            {
                if (!positionsByCode.TryGetValue(positionCode, out position))
                {
                    errors.Add(new EmployeeImportError(
                        row.RowNumber,
                        "Position Code",
                        $"Position code '{positionCode}' does not exist."));
                    position = null;
                }
                else if (!position.IsActive &&
                         (existing is null ||
                          existing.PositionId != position.Id))
                {
                    errors.Add(new EmployeeImportError(
                        row.RowNumber,
                        "Position Code",
                        $"Position '{position.Code}' is inactive."));
                    position = null;
                }
            }

            var statusText = Normalize(row.Status);
            var isActive = true;

            if (statusText is null ||
                statusText.Equals("Active", StringComparison.OrdinalIgnoreCase))
            {
                isActive = true;
            }
            else if (statusText.Equals(
                         "Inactive",
                         StringComparison.OrdinalIgnoreCase))
            {
                isActive = false;
            }
            else
            {
                errors.Add(new EmployeeImportError(
                    row.RowNumber,
                    "Status",
                    "Status must be 'Active' or 'Inactive'."));
            }

            if (errors.Count > errorCountBefore)
            {
                continue;
            }

            validatedRows.Add(new ValidatedRow(
                employeeNumber!,
                firstName!,
                middleName,
                lastName!,
                department!,
                position,
                workEmail,
                contactNumber,
                isActive,
                existing));
        }

        if (errors.Count > 0)
        {
            return new EmployeeImportResult(
                rows.Count,
                Created: 0,
                Updated: 0,
                Unchanged: 0,
                errors);
        }

        var created = 0;
        var updated = 0;
        var unchanged = 0;
        var deactivatedEmployeeIds = new List<Guid>();

        foreach (var item in validatedRows)
        {
            if (item.Existing is not null)
            {
                var existing = item.Existing;

                var detailsChanged =
                    !string.Equals(
                        existing.FirstName,
                        item.FirstName,
                        StringComparison.Ordinal) ||
                    !string.Equals(
                        existing.LastName,
                        item.LastName,
                        StringComparison.Ordinal) ||
                    !string.Equals(
                        existing.MiddleName,
                        item.MiddleName,
                        StringComparison.Ordinal) ||
                    !string.Equals(
                        existing.WorkEmail,
                        item.WorkEmail,
                        StringComparison.Ordinal) ||
                    !string.Equals(
                        existing.ContactNumber,
                        item.ContactNumber,
                        StringComparison.Ordinal) ||
                    existing.DepartmentId != item.Department.Id ||
                    existing.PositionId != item.Position?.Id;

                var statusChanged = existing.IsActive != item.IsActive;

                if (!detailsChanged && !statusChanged)
                {
                    unchanged++;
                    continue;
                }

                if (detailsChanged)
                {
                    existing.UpdateDetails(
                        item.FirstName,
                        item.LastName,
                        item.Department.Id,
                        item.Position?.Id,
                        item.MiddleName,
                        item.WorkEmail,
                        item.ContactNumber);
                }

                if (statusChanged)
                {
                    if (item.IsActive)
                    {
                        existing.Activate();
                    }
                    else
                    {
                        existing.Deactivate();
                        deactivatedEmployeeIds.Add(existing.Id);
                    }
                }

                updated++;
            }
            else
            {
                var employee = new Employee(
                    item.EmployeeNumber,
                    item.FirstName,
                    item.LastName,
                    item.Department.Id,
                    item.Position?.Id,
                    item.MiddleName,
                    item.WorkEmail,
                    item.ContactNumber);

                if (!item.IsActive)
                {
                    employee.Deactivate();
                }

                await employeeRepository.AddAsync(
                    employee,
                    cancellationToken);
                created++;
            }
        }

        if (created > 0 || updated > 0)
        {
            await employeeRepository.SaveChangesAsync(cancellationToken);
        }

        // Deactivating an employee must revoke linked user sessions, matching
        // the single-record status workflow.
        foreach (var employeeId in deactivatedEmployeeIds)
        {
            await userAccountSynchronizer.InvalidateSessionsAsync(
                employeeId,
                cancellationToken);
        }

        return new EmployeeImportResult(
            rows.Count,
            created,
            updated,
            unchanged,
            Errors: []);
    }

    private byte[] WriteWorkbook(
        IReadOnlyCollection<EmployeeSpreadsheetRow> rows)
    {
        using var stream = new MemoryStream();
        spreadsheetCodec.Write(stream, rows);
        return stream.ToArray();
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool? ParseStatusFilter(string? status)
    {
        var normalized = Normalize(status);

        if (normalized is null ||
            normalized.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (normalized.Equals("active", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (normalized.Equals("inactive", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw new ArgumentException(
            "Status filter must be 'active', 'inactive', or 'all'.");
    }

    private static bool MatchesStatus(Employee employee, bool? isActiveFilter) =>
        isActiveFilter is null || employee.IsActive == isActiveFilter.Value;

    private static bool MatchesDepartment(Employee employee, Guid? departmentId) =>
        departmentId is null || employee.DepartmentId == departmentId.Value;

    private static bool MatchesSearch(Employee employee, string? search)
    {
        if (search is null)
        {
            return true;
        }

        var fullName = string.Join(
            " ",
            new[] { employee.FirstName, employee.MiddleName, employee.LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part)));

        return employee.EmployeeNumber.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) ||
               employee.FirstName.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) ||
               employee.LastName.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) ||
               employee.MiddleName?.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) == true ||
               fullName.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record ValidatedRow(
        string EmployeeNumber,
        string FirstName,
        string? MiddleName,
        string LastName,
        Department Department,
        Position? Position,
        string? WorkEmail,
        string? ContactNumber,
        bool IsActive,
        Employee? Existing);
}
