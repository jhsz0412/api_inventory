using System.Reflection;
using System.Security.Claims;
using BuildingBlocks.Application.Security;
using InventoryManagement.Api.Authorization;
using Microsoft.AspNetCore.Authorization;
using Organization.Presentation.Controllers;

namespace InventoryManagement.UnitTests.Organization;

public class EmployeesControllerAuthorizationTests
{
    [Theory]
    [InlineData(nameof(EmployeesController.GetCurrent))]
    [InlineData(nameof(EmployeesController.GetCurrentProfilePicture))]
    public void CurrentProfileActions_RequireAuthenticationWithoutDirectoryPermission(string actionName)
    {
        var action = typeof(EmployeesController).GetMethod(actionName);
        Assert.NotNull(action);
        Assert.NotNull(action.GetCustomAttribute<AuthorizeAttribute>());
        Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Null(action.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.DoesNotContain(action.GetParameters(), parameter => parameter.ParameterType == typeof(Guid));
    }

    [Theory]
    [InlineData(nameof(EmployeesController.GetAll))]
    [InlineData(nameof(EmployeesController.GetById))]
    [InlineData(nameof(EmployeesController.GetProfilePicture))]
    [InlineData(nameof(EmployeesController.GetSignatureImage))]
    [InlineData(nameof(EmployeesController.Export))]
    public void EmployeeReadActions_RequireReadPermissionPolicy(
        string actionName)
    {
        AssertPolicy(actionName, "permission:employees.read");
    }

    [Theory]
    [InlineData(nameof(EmployeesController.Create))]
    [InlineData(nameof(EmployeesController.Update))]
    [InlineData(nameof(EmployeesController.UpdateStatus))]
    [InlineData(nameof(EmployeesController.DownloadImportTemplate))]
    [InlineData(nameof(EmployeesController.Import))]
    public void EmployeeWriteActions_RequireManagePermissionPolicy(
        string actionName)
    {
        AssertPolicy(actionName, "permission:employees.manage");
    }

    [Theory]
    [InlineData("employees.read")]
    [InlineData("employees.manage")]
    public async Task GlobalReadOnlyUser_DoesNotSatisfyEmployeePermissions(
        string permission)
    {
        // Arrange
        var user = CreateUser(AccessPermissions.DataGlobalRead);
        var requirement = new PermissionRequirement(permission);
        var context = new AuthorizationHandlerContext(
            [requirement],
            user,
            resource: null);

        var handler = new PermissionAuthorizationHandler();

        // Act
        await handler.HandleAsync(context);

        // Assert
        Assert.False(context.HasSucceeded);
    }

    private static void AssertPolicy(
        string actionName,
        string expectedPolicy)
    {
        var action = typeof(EmployeesController)
            .GetMethod(
                actionName,
                BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(expectedPolicy, authorize.Policy);
    }

    private static ClaimsPrincipal CreateUser(params string[] permissions)
    {
        var claims = permissions.Select(
            permission => new Claim("permission", permission));

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, "Test"));
    }
}
