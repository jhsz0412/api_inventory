using BuildingBlocks.Application.Security;
using BuildingBlocks.Application.Spreadsheets;
using Identity.Application.Authorization;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Identity.Infrastructure.Security;
using InventoryManagement.Api.Integrations;
using InventoryManagement.Api.Integrations.SettingsSpreadsheets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Identity;

public class IdentitySpreadsheetTests
{
    private static readonly SettingsWorkbookSheet Users = new("Users", "users",
        ["Employee Number", "Username", "Email", "Status"]);
    private static readonly SettingsWorkbookSheet Roles = new("Roles", "roles",
        ["Role Name", "Description"]);
    private static readonly SettingsWorkbookSheet Permissions = new("Permissions", "permissions",
        ["Permission Code", "Name", "Description"]);

    [Fact]
    public async Task Users_MatchEmployeeNumberAndPreserveCredentialsAndRoles()
    {
        await using var app = new TestApp();
        var user = await app.SeedUserAsync();
        var role = new Role { Name = "Clerk" };
        app.Db.Roles.Add(role);
        app.Db.UserRoles.Add(new UserRole { RoleId = role.Id, UserId = user.Id });
        await app.Db.SaveChangesAsync();
        var stamp = user.SecurityStamp;

        using var import = app.Book(Users, [" emp-0001 ", "renamed.user", "NEW@EXAMPLE.COM", "Inactive"]);
        var result = await app.Service.ImportAsync(IdentityWorkbook.Users, import, default);
        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Updated);
        Assert.Equal("renamed.user", user.UserName);
        Assert.Equal("new@example.com", user.Email);
        Assert.False(user.IsActive);
        Assert.NotEqual(stamp, user.SecurityStamp);
        Assert.Equal("existing-hash", user.PasswordHash);
        Assert.Equal(role.Id, (await app.Db.UserRoles.SingleAsync()).RoleId);

        var export = await app.Service.ExportAsync(IdentityWorkbook.Users, "EMP-0001", "inactive", default);
        using var exported = new MemoryStream(export.Content);
        var row = Assert.Single(app.Workbook.Read(exported, Users));
        Assert.Equal("EMP-0001", row.Required("Employee Number", 50));
        Assert.Equal("Inactive", row.Required("Status", 8));
        Assert.Matches(@"^users-inactive-\d{2}-\d{2}-\d{4}\.xlsx$", export.FileName);
        exported.Position = 0;
        var repeated = await app.Service.ImportAsync(IdentityWorkbook.Users, exported, default);
        Assert.Equal(1, repeated.Unchanged);
    }

    [Fact]
    public async Task Users_RejectTheEntireWorkbookWhenAnEmployeeHasNoAccount()
    {
        await using var app = new TestApp();
        var user = await app.SeedUserAsync();
        app.Organization.Employees.Add(new Employee("EMP-0002", "New", "Employee", app.Department.Id));
        await app.Organization.SaveChangesAsync();
        using var import = app.Book(Users,
            ["EMP-0001", "renamed.user", "updated@example.com", "Inactive"],
            ["EMP-0002", "new.user", "new@example.com", "Active"]);

        var result = await app.Service.ImportAsync(IdentityWorkbook.Users, import, default);

        var error = Assert.Single(result.Errors);
        Assert.Equal(3, error.RowNumber);
        Assert.Equal("Employee Number", error.Column);
        Assert.Equal(0, result.Created);
        Assert.Equal(0, result.Updated);
        Assert.True(user.IsActive);
        Assert.Equal("original.user", user.UserName);
        Assert.Single(await app.Db.Users.ToListAsync());
    }

    [Fact]
    public async Task RolesAndPermissions_UpdateDefinitionsAndPreserveAssignments()
    {
        await using var app = new TestApp();
        var user = await app.SeedUserAsync();
        var role = new Role { Name = "Clerk", Description = "Old description" };
        var permission = new Permission { Code = "inventory.items.read", Name = "Old label" };
        app.Db.Roles.Add(role);
        app.Db.Permissions.Add(permission);
        app.Db.UserRoles.Add(new UserRole { RoleId = role.Id, UserId = user.Id });
        app.Db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        await app.Db.SaveChangesAsync();
        var stamp = user.SecurityStamp;

        using var roles = app.Book(Roles, ["clerk", "New description"], ["Storekeeper", null]);
        using var permissions = app.Book(Permissions,
            ["INVENTORY.ITEMS.READ", "View items", null], ["catalog.report.read", "View catalog report", null]);
        var roleResult = await app.Service.ImportAsync(IdentityWorkbook.Roles, roles, default);
        var permissionResult = await app.Service.ImportAsync(IdentityWorkbook.Permissions, permissions, default);

        Assert.Equal((1, 1), (roleResult.Created, roleResult.Updated));
        Assert.Equal((1, 1), (permissionResult.Created, permissionResult.Updated));
        Assert.Equal("Clerk", role.Name);
        Assert.Equal("inventory.items.read", permission.Code);
        Assert.Equal("New description", role.Description);
        Assert.Equal("View items", permission.Name);
        Assert.Equal(permission.Id, (await app.Db.RolePermissions.SingleAsync()).PermissionId);
        Assert.Equal(role.Id, (await app.Db.UserRoles.SingleAsync()).RoleId);
        Assert.Equal(stamp, user.SecurityStamp);
    }

    private sealed class TestApp : IAsyncDisposable
    {
        public IdentityDbContext Db { get; } = new(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        public OrganizationDbContext Organization { get; } = new(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        public ClosedXmlSettingsWorkbook Workbook { get; } = new();
        public Department Department { get; } = new("FIN", "Finance");
        public IdentitySpreadsheetService Service { get; }

        public TestApp()
        {
            var employeeLookup = new EmployeeAccountLookup(Organization);
            var userRepository = new UserRepository(Db);
            var resolver = new EffectivePermissionResolver(new UserRoleRepository(Db), new RolePermissionRepository(Db));
            var sessions = new UserSessionService(new UserSessionRepository(Db), userRepository, employeeLookup,
                resolver, new JwtTokenService(new ConfigurationBuilder().Build()), TimeProvider.System);
            var users = new UserService(userRepository, employeeLookup, new PasswordHashingService(), sessions);
            Service = new(users, new RoleRepository(Db), new PermissionRepository(Db), employeeLookup,
                new TestAccess(Department.Id), Workbook, new ImmediateSettingsTransaction<IdentitySpreadsheetService>());
        }

        public async Task<User> SeedUserAsync()
        {
            var employee = new Employee("EMP-0001", "Test", "Employee", Department.Id);
            Organization.Departments.Add(Department);
            Organization.Employees.Add(employee);
            await Organization.SaveChangesAsync();
            var user = new User
            {
                EmployeeId = employee.Id,
                UserName = "original.user",
                Email = "original@example.com",
                PasswordHash = "existing-hash"
            };
            Db.Users.Add(user);
            await Db.SaveChangesAsync();
            return user;
        }

        public MemoryStream Book(SettingsWorkbookSheet sheet, params object?[][] rows) =>
            new(Workbook.Write(sheet, rows));

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await Organization.DisposeAsync();
        }
    }

    private sealed class TestAccess(Guid departmentId) : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(CancellationToken token = default) =>
            Task.FromResult<AccessContext?>(new(Guid.NewGuid(), Guid.NewGuid(), departmentId, ["employees.read"]));
    }
}

internal sealed class ImmediateSettingsTransaction<T> : ISettingsImportTransaction<T>
{
    public Task<SettingsImportResult> ImportAsync(
        Func<Task<SettingsImportResult>> import, CancellationToken cancellationToken) => import();
}
