using System.ComponentModel.DataAnnotations;
using BuildingBlocks.Application.Security;
using BuildingBlocks.Application.Spreadsheets;
using Identity.Application.DTOs.Users;
using Identity.Application.Interfaces;

namespace Identity.Application.Services;

public enum IdentityWorkbook
{
    Users,
    Roles,
    Permissions
}

public sealed class IdentitySpreadsheetService(
    IUserService users,
    IRoleRepository roles,
    IPermissionRepository permissions,
    IUserSpreadsheetEmployeeLookup employees,
    IAccessContextProvider accessContext,
    ISettingsWorkbook workbook,
    ISettingsImportTransaction<IdentitySpreadsheetService> transaction)
{
    private const string EmployeeNumber = "Employee Number";
    private const string Username = "Username";
    private const string Email = "Email";
    private const string Status = "Status";
    private const string RoleName = "Role Name";
    private const string PermissionCode = "Permission Code";
    private const string Name = "Name";
    private const string Description = "Description";
    private static readonly StringComparer KeyComparer = StringComparer.OrdinalIgnoreCase;

    private static SettingsWorkbookSheet Sheet(IdentityWorkbook resource) => resource switch
    {
        IdentityWorkbook.Users => new("Users", "users", [EmployeeNumber, Username, Email, Status]),
        IdentityWorkbook.Roles => new("Roles", "roles", [RoleName, Description]),
        IdentityWorkbook.Permissions => new("Permissions", "permissions", [PermissionCode, Name, Description]),
        _ => throw new ArgumentOutOfRangeException(nameof(resource))
    };

    public SettingsWorkbookDownload CreateTemplate(IdentityWorkbook resource)
    {
        var sheet = Sheet(resource);
        return new(workbook.Write(sheet, []), sheet.TemplateFileName);
    }

    public async Task<SettingsWorkbookDownload> ExportAsync(
        IdentityWorkbook resource, string? search, string? status, CancellationToken token)
    {
        var sheet = Sheet(resource);
        var filter = new SettingsWorkbookFilter(search, status);
        var rows = resource switch
        {
            IdentityWorkbook.Users => await ExportUsersAsync(filter, token),
            IdentityWorkbook.Roles => (await roles.GetAllAsync(token))
                .Where(role => filter.Matches(role.Name))
                .Select(role => new object?[] { role.Name, role.Description }),
            IdentityWorkbook.Permissions => (await permissions.GetAllAsync(token))
                .Where(permission => filter.Matches(permission.Code, permission.Name))
                .Select(permission => new object?[] { permission.Code, permission.Name, permission.Description }),
            _ => throw new ArgumentOutOfRangeException(nameof(resource))
        };
        return new(workbook.Write(sheet, rows), sheet.ExportFileName(filter.Status));
    }

    private async Task<IEnumerable<object?[]>> ExportUsersAsync(SettingsWorkbookFilter filter, CancellationToken token)
    {
        var accounts = await users.GetAllAsync(token);
        var directory = await employees.GetByIdsAsync(accounts.Select(user => user.EmployeeId).Distinct().ToArray(), token);
        var access = await accessContext.GetAsync(token);
        return accounts.Where(user => filter.Includes(user.IsActive))
            .Select(user => (User: user, Employee: directory.GetValueOrDefault(user.EmployeeId)))
            .Where(entry => filter.Matches(entry.User.UserName, entry.User.Email,
                EmployeeSearchText(entry.Employee, access)))
            .Select(entry => new object?[] { entry.Employee?.EmployeeNumber, entry.User.UserName, entry.User.Email,
                SettingsWorkbookFilter.StatusText(entry.User.IsActive) });
    }

    private static string? EmployeeSearchText(UserSpreadsheetEmployee? employee, AccessContext? access)
    {
        if (employee is null)
            return null;
        if (access is not null && access.HasPermission("employees.read") &&
            (access.HasGlobalAccess || access.DepartmentId == employee.DepartmentId))
        {
            return string.Join(" ", employee.EmployeeNumber, employee.FirstName,
                employee.LastName, employee.MiddleName ?? string.Empty);
        }
        return employee.EmployeeNumber;
    }

    public Task<SettingsImportResult> ImportAsync(IdentityWorkbook resource, Stream stream, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var sheet = Sheet(resource);
        var rows = workbook.Read(stream, sheet);
        if (rows.Count == 0)
            throw new ArgumentException($"The '{sheet.Name}' sheet contains no records.");

        return transaction.ImportAsync(() => ApplyAsync(resource, rows, token), token);
    }

    private async Task<SettingsImportResult> ApplyAsync(
        IdentityWorkbook resource, IReadOnlyList<SettingsWorkbookRow> rows, CancellationToken token)
    {
        var buildChange = resource switch
        {
            IdentityWorkbook.Users => await PrepareUsersAsync(token),
            IdentityWorkbook.Roles => await PrepareRolesAsync(token),
            IdentityWorkbook.Permissions => await PreparePermissionsAsync(token),
            _ => throw new ArgumentOutOfRangeException(nameof(resource))
        };
        var changes = new List<Change>();
        var errors = new List<SettingsImportError>();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (buildChange(row) is { } change)
                    changes.Add(change);
            }
            catch (SettingsWorkbookRowException exception)
            {
                errors.Add(exception.Error);
            }
        }

        if (errors.Count > 0)
            return SettingsImportResult.Rejected(rows.Count, errors);

        foreach (var change in changes)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                await change.Apply();
            }
            catch (Exception exception) when (
                exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
            {
                return SettingsImportResult.Rejected(rows.Count, [change.Row.Error(change.Column, exception.Message).Error]);
            }
        }

        var created = changes.Count(change => change.IsNew);
        return new(rows.Count, created, changes.Count - created, rows.Count - changes.Count, []);
    }

    private async Task<Func<SettingsWorkbookRow, Change?>> PrepareUsersAsync(CancellationToken token)
    {
        var accounts = await users.GetAllAsync(token);
        var directory = await employees.GetByIdsAsync(accounts.Select(user => user.EmployeeId).Distinct().ToArray(), token);
        var byEmployee = accounts.Where(user => directory.ContainsKey(user.EmployeeId))
            .ToLookup(user => directory[user.EmployeeId].EmployeeNumber, KeyComparer);
        var currentAliases = accounts.SelectMany(account => new[]
        {
            (Alias: account.UserName, account.Id),
            (Alias: account.Email, account.Id)
        }).ToLookup(entry => entry.Alias, entry => entry.Id, KeyComparer);
        var importedAliases = new Dictionary<string, Guid>(KeyComparer);
        var seen = new HashSet<string>(KeyComparer);

        return row =>
        {
            var number = row.Required(EmployeeNumber, 50);
            RequireUnique(row, EmployeeNumber, number, seen);
            var existing = byEmployee[number].Take(2).ToArray() switch
            {
                [var account] => account,
                [] => throw row.Error(EmployeeNumber,
                    "This employee has no user account. Use Add to create one."),
                _ => throw row.Error(EmployeeNumber, "This employee number matches more than one account.")
            };
            var name = row.Required(Username, 100, 3);
            var email = row.Required(Email, 256).ToLowerInvariant();
            if (!new EmailAddressAttribute().IsValid(email))
                throw row.Error(Email, "Enter a valid email address.");
            var active = row.Active(existing.IsActive);
            var detailsChanged = existing.UserName != name || existing.Email != email;
            if (detailsChanged)
            {
                CheckAlias(row, Username, name, existing.Id, currentAliases, importedAliases);
                CheckAlias(row, Email, email, existing.Id, currentAliases, importedAliases);
                importedAliases[name] = existing.Id;
                importedAliases[email] = existing.Id;
            }

            if (!detailsChanged && existing.IsActive == active)
                return null;

            return new(row, detailsChanged ? Username : Status, false, async () =>
            {
                if (detailsChanged && await users.UpdateAsync(existing.Id, new UpdateUserRequest
                    { EmployeeId = existing.EmployeeId, UserName = name, Email = email }, token) is null)
                {
                    throw new InvalidOperationException("The user account is no longer available.");
                }

                if (existing.IsActive != active && !await users.SetStatusAsync(existing.Id, active, token))
                    throw new InvalidOperationException("The user account is no longer available.");
            });
        };
    }

    private static void CheckAlias(
        SettingsWorkbookRow row, string column, string alias, Guid owner,
        ILookup<string, Guid> current, Dictionary<string, Guid> proposed)
    {
        if (current[alias].Any(id => id != owner) ||
            (proposed.TryGetValue(alias, out var proposedOwner) && proposedOwner != owner))
        {
            throw row.Error(column, "This sign-in name is already used by another account.");
        }
    }

    private async Task<Func<SettingsWorkbookRow, Change?>> PrepareRolesAsync(CancellationToken token)
    {
        var saved = (await roles.GetAllAsync(token)).ToDictionary(role => role.Name, KeyComparer);
        var seen = new HashSet<string>(KeyComparer);
        return row =>
        {
            var name = row.Required(RoleName, 100, 2);
            RequireUnique(row, RoleName, name, seen);
            var description = row.Text(Description, 500);
            if (!saved.TryGetValue(name, out var existing))
            {
                return new(row, RoleName, true, async () =>
                {
                    await roles.AddAsync(new() { Name = name, Description = description, CreatedUtc = DateTimeOffset.UtcNow }, token);
                    await roles.SaveChangesAsync(token);
                });
            }

            return existing.Description == description ? null : new(row, Description, false, async () =>
            {
                var role = await roles.FindByIdAsync(existing.Id, token)
                    ?? throw new InvalidOperationException("The role is no longer available.");
                role.Description = description;
                await roles.SaveChangesAsync(token);
            });
        };
    }

    private async Task<Func<SettingsWorkbookRow, Change?>> PreparePermissionsAsync(CancellationToken token)
    {
        var saved = (await permissions.GetAllAsync(token)).ToDictionary(permission => permission.Code, KeyComparer);
        var seen = new HashSet<string>(KeyComparer);
        return row =>
        {
            var code = row.Required(PermissionCode, 150, 3).ToLowerInvariant();
            if (code.Any(char.IsWhiteSpace))
                throw row.Error(PermissionCode, "Permission code cannot contain whitespace.");
            RequireUnique(row, PermissionCode, code, seen);
            var name = row.Required(Name, 150, 2);
            var description = row.Text(Description, 500);
            if (!saved.TryGetValue(code, out var existing))
            {
                return new(row, PermissionCode, true, async () =>
                {
                    await permissions.AddAsync(new()
                    {
                        Code = code, Name = name, Description = description, CreatedUtc = DateTimeOffset.UtcNow
                    }, token);
                    await permissions.SaveChangesAsync(token);
                });
            }

            return existing.Name == name && existing.Description == description ? null : new(row, Name, false, async () =>
            {
                var permission = await permissions.FindByIdAsync(existing.Id, token)
                    ?? throw new InvalidOperationException("The permission is no longer available.");
                permission.Name = name;
                permission.Description = description;
                await permissions.SaveChangesAsync(token);
            });
        };
    }

    private static void RequireUnique(SettingsWorkbookRow row, string column, string key, HashSet<string> seen)
    {
        if (!seen.Add(key))
            throw row.Error(column, "This value appears more than once in the workbook.");
    }

    private sealed record Change(SettingsWorkbookRow Row, string Column, bool IsNew, Func<Task> Apply);
}
