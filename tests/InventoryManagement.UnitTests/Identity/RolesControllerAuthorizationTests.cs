using System.Reflection;
using Identity.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Identity;

public class RolesControllerAuthorizationTests
{
    private const string ManagePolicy = "permission:identity.roles.manage";

    [Theory]
    [InlineData(nameof(RolesController.Create))]
    [InlineData(nameof(RolesController.GetAll))]
    [InlineData(nameof(RolesController.GetById))]
    [InlineData(nameof(RolesController.Update))]
    [InlineData(nameof(RolesController.Delete))]
    public void RoleManagementActions_RequireManagePermissionPolicy(
        string actionName)
    {
        var action = GetAction(actionName);
        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ManagePolicy, authorize.Policy);
    }

    private static MethodInfo GetAction(string actionName)
    {
        var action = typeof(RolesController).GetMethod(actionName);

        Assert.NotNull(action);

        return action;
    }
}
