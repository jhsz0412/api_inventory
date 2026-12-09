using System.Reflection;
using Identity.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Identity;

public class PermissionsControllerAuthorizationTests
{
    private const string ManagePolicy =
        "permission:identity.permissions.manage";

    [Theory]
    [InlineData(nameof(PermissionsController.Create))]
    [InlineData(nameof(PermissionsController.GetAll))]
    [InlineData(nameof(PermissionsController.GetById))]
    [InlineData(nameof(PermissionsController.Update))]
    [InlineData(nameof(PermissionsController.Delete))]
    public void PermissionManagementActions_RequireManagePermissionPolicy(
        string actionName)
    {
        var action = GetAction(
            typeof(PermissionsController), actionName);
        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ManagePolicy, authorize.Policy);
    }

    [Theory]
    [InlineData(nameof(RolePermissionsController.Assign))]
    [InlineData(nameof(RolePermissionsController.Replace))]
    [InlineData(nameof(RolePermissionsController.GetPermissions))]
    [InlineData(nameof(RolePermissionsController.Remove))]
    [InlineData(nameof(RolePermissionsController.RemoveAll))]
    public void RolePermissionActions_RequireManagePermissionPolicy(
        string actionName)
    {
        var action = GetAction(
            typeof(RolePermissionsController), actionName);
        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ManagePolicy, authorize.Policy);
    }

    [Fact]
    public void PermissionRolesAction_RequiresManagePermissionPolicy()
    {
        var action = GetAction(
            typeof(PermissionRolesController),
            nameof(PermissionRolesController.GetRoles));
        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ManagePolicy, authorize.Policy);
    }

    private static MethodInfo GetAction(
        Type controllerType,
        string actionName)
    {
        var action = controllerType.GetMethod(actionName);

        Assert.NotNull(action);

        return action;
    }
}
