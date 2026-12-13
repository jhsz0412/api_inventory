using System.Security.Claims;
using BuildingBlocks.Application.Security;
using InventoryManagement.Api.Authorization;
using Microsoft.AspNetCore.Authorization;

namespace InventoryManagement.UnitTests.Identity;

public class PermissionAuthorizationHandlerTests
{
    [Fact]
    public async Task GlobalReadPermission_DoesNotSatisfyFunctionalPermission()
    {
        // Arrange
        var user = CreateUser(
            AccessPermissions.DataGlobalRead);

        var requirement = new PermissionRequirement(
            "requisitions.read");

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
    public async Task FunctionalPermission_SatisfiesItsOwnRequirement()
    {
        // Arrange
        var user = CreateUser("requisitions.read");

        var requirement = new PermissionRequirement(
            "requisitions.read");

        var context = new AuthorizationHandlerContext(
            [requirement],
            user,
            resource: null);

        var handler = new PermissionAuthorizationHandler();

        // Act
        await handler.HandleAsync(context);

        // Assert
        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task GlobalReadPermission_SatisfiesGlobalReadPolicy()
    {
        // Arrange
        var user = CreateUser(
            AccessPermissions.DataGlobalRead);

        var requirement = new PermissionRequirement(
            AccessPermissions.DataGlobalRead);

        var context = new AuthorizationHandlerContext(
            [requirement],
            user,
            resource: null);

        var handler = new PermissionAuthorizationHandler();

        // Act
        await handler.HandleAsync(context);

        // Assert
        Assert.True(context.HasSucceeded);
    }

    private static ClaimsPrincipal CreateUser(params string[] permissions)
    {
        var claims = permissions.Select(
            permission => new Claim("permission", permission));

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, "Test"));
    }
}
