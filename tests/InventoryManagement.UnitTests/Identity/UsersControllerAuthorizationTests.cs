using System.Reflection;
using Identity.Presentation.Controllers;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Identity;

public class UsersControllerAuthorizationTests
{
    private const string ManagePolicy = "permission:identity.users.manage";

    [Theory]
    [InlineData(nameof(UsersController.GetAll))]
    [InlineData(nameof(UsersController.GetById))]
    [InlineData(nameof(UsersController.Create))]
    [InlineData(nameof(UsersController.Update))]
    [InlineData(nameof(UsersController.UpdateStatus))]
    public void UserManagementActions_RequireManagePermissionPolicy(
        string actionName)
    {
        var action = GetAction(actionName);
        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ManagePolicy, authorize.Policy);
    }

    [Fact]
    public void ChangePassword_RequiresAuthenticationWithoutManagementPolicy()
    {
        var action = GetAction(nameof(UsersController.ChangePassword));
        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Null(authorize.Policy);
        Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Theory]
    [InlineData(nameof(UsersController.Login))]
    [InlineData(nameof(UsersController.Refresh))]
    [InlineData(nameof(UsersController.Logout))]
    public void CookieSessionEndpoints_AreReachableWithoutABearerToken(string actionName)
    {
        var action = GetAction(actionName);

        Assert.NotNull(
            action.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Null(
            action.GetCustomAttribute<AuthorizeAttribute>());
    }

    [Theory]
    [InlineData(nameof(UsersController.GetCurrentUser))]
    [InlineData(nameof(UsersController.RecordActivity))]
    public void AccountAndActivityEndpoints_RequireAuthentication(
        string actionName)
    {
        var action = GetAction(actionName);

        Assert.NotNull(
            action.GetCustomAttribute<AuthorizeAttribute>());
    }

    private static MethodInfo GetAction(string actionName)
    {
        var action = typeof(UsersController).GetMethod(actionName);

        Assert.NotNull(action);

        return action;
    }
}
