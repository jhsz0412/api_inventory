using System.Reflection;
using System.Security.Claims;
using BuildingBlocks.Application.Security;
using InventoryManagement.Api.Authorization;
using Microsoft.AspNetCore.Authorization;
using Planning.Presentation.Controllers;

namespace InventoryManagement.UnitTests.Planning;

public class PpmpsControllerAuthorizationTests
{
    [Theory]
    [InlineData(nameof(PpmpsController.GetAll), "permission:planning.ppmp.read")]
    [InlineData(nameof(PpmpsController.GetById), "permission:planning.ppmp.read")]
    [InlineData(nameof(PpmpsController.GetItems), "permission:planning.ppmp.read")]
    [InlineData(nameof(PpmpsController.Create), "permission:planning.ppmp.create")]
    [InlineData(nameof(PpmpsController.Update), "permission:planning.ppmp.update")]
    [InlineData(nameof(PpmpsController.Submit), "permission:planning.ppmp.submit")]
    [InlineData(nameof(PpmpsController.Approve), "permission:planning.ppmp.approve")]
    [InlineData(nameof(PpmpsController.ReturnForRevision), "permission:planning.ppmp.return")]
    [InlineData(nameof(PpmpsController.Reject), "permission:planning.ppmp.reject")]
    [InlineData(nameof(PpmpsController.AddItem), "permission:planning.ppmp.update")]
    [InlineData(nameof(PpmpsController.UpdateItem), "permission:planning.ppmp.update")]
    [InlineData(nameof(PpmpsController.RemoveItem), "permission:planning.ppmp.update")]
    [InlineData(nameof(PpmpsController.GetUtilization), "permission:planning.ppmp.utilization.read")]
    [InlineData(nameof(PpmpsController.GetItemUtilization), "permission:planning.ppmp.utilization.read")]
    public void PlanningActions_KeepTheirExistingPermissionPolicy(
        string actionName,
        string expectedPolicy)
    {
        AssertPolicy(actionName, expectedPolicy);
    }

    [Theory]
    [InlineData("planning.ppmp.read")]
    [InlineData("planning.ppmp.create")]
    [InlineData("planning.ppmp.update")]
    [InlineData("planning.ppmp.submit")]
    [InlineData("planning.ppmp.approve")]
    [InlineData("planning.ppmp.return")]
    [InlineData("planning.ppmp.reject")]
    [InlineData("planning.ppmp.utilization.read")]
    public async Task GlobalReadOnlyUser_DoesNotSatisfyPlanningPermissions(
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

    [Fact]
    public async Task GlobalReadPermission_DoesNotGrantFunctionalPermission()
    {
        // Arrange
        var user = CreateUser(AccessPermissions.DataGlobalRead);
        var requirement = new PermissionRequirement("planning.ppmp.update");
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
        var action = typeof(PpmpsController)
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
