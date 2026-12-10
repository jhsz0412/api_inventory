using System.Reflection;
using Identity.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Identity;

public class UserRolesControllerAuthorizationTests
{
    private const string ManagePolicy =
        "permission:identity.users.roles.manage";

    [Theory]
    [InlineData(nameof(UserRolesController.AssignRole))]
    [InlineData(nameof(UserRolesController.GetRoles))]
    [InlineData(nameof(UserRolesController.ReplaceRoles))]
    [InlineData(nameof(UserRolesController.RemoveRole))]
    public void UserRoleActions_RequireManagePermissionPolicy(
        string actionName)
    {
        var action = GetAction(
            typeof(UserRolesController), actionName);
        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ManagePolicy, authorize.Policy);
    }

    [Fact]
    public void RoleUsersAction_RequiresManagePermissionPolicy()
    {
        var action = GetAction(
            typeof(RoleUsersController),
            nameof(RoleUsersController.GetUsers));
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
