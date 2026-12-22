using System.Reflection;
using System.Security.Claims;
using BuildingBlocks.Application.Security;
using InventoryManagement.Api.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.Options;
using Organization.Presentation.Controllers;

namespace InventoryManagement.UnitTests.Organization;

/// <summary>
/// Phase 10A regression tests for the Organization endpoints that were
/// previously anonymous: groups, group members, and positions.
/// </summary>
public class OrganizationControllerAuthorizationTests
{
    public static TheoryData<Type, string, string> ReadActions => new()
    {
        { typeof(GroupsController), nameof(GroupsController.GetAll), "permission:groups.read" },
        { typeof(GroupsController), nameof(GroupsController.GetById), "permission:groups.read" },
        { typeof(GroupsController), nameof(GroupsController.Export), "permission:groups.read" },
        { typeof(GroupMembersController), nameof(GroupMembersController.GetMembers), "permission:groups.read" },
        { typeof(PositionsController), nameof(PositionsController.GetAll), "permission:positions.read" },
        { typeof(PositionsController), nameof(PositionsController.GetById), "permission:positions.read" },
        { typeof(PositionsController), nameof(PositionsController.Export), "permission:positions.read" }
    };

    public static TheoryData<Type, string, string> ManageActions => new()
    {
        { typeof(GroupsController), nameof(GroupsController.Create), "permission:groups.manage" },
        { typeof(GroupsController), nameof(GroupsController.Update), "permission:groups.manage" },
        { typeof(GroupsController), nameof(GroupsController.UpdateStatus), "permission:groups.manage" },
        { typeof(GroupsController), nameof(GroupsController.DownloadImportTemplate), "permission:groups.manage" },
        { typeof(GroupsController), nameof(GroupsController.Import), "permission:groups.manage" },
        { typeof(GroupMembersController), nameof(GroupMembersController.AddMembers), "permission:groups.manage" },
        { typeof(GroupMembersController), nameof(GroupMembersController.CopyMembers), "permission:groups.manage" },
        { typeof(GroupMembersController), nameof(GroupMembersController.RemoveMember), "permission:groups.manage" },
        { typeof(PositionsController), nameof(PositionsController.Create), "permission:positions.manage" },
        { typeof(PositionsController), nameof(PositionsController.Update), "permission:positions.manage" },
        { typeof(PositionsController), nameof(PositionsController.UpdateStatus), "permission:positions.manage" },
        { typeof(PositionsController), nameof(PositionsController.DownloadImportTemplate), "permission:positions.manage" },
        { typeof(PositionsController), nameof(PositionsController.Import), "permission:positions.manage" }
    };

    [Theory]
    [MemberData(nameof(ReadActions))]
    public void ReadActions_RequireReadPermissionPolicy(
        Type controllerType,
        string actionName,
        string expectedPolicy)
    {
        AssertActionPolicy(controllerType, actionName, expectedPolicy);
    }

    [Theory]
    [MemberData(nameof(ManageActions))]
    public void ManageActions_RequireManagePermissionPolicy(
        Type controllerType,
        string actionName,
        string expectedPolicy)
    {
        AssertActionPolicy(controllerType, actionName, expectedPolicy);
    }

    [Theory]
    [InlineData(typeof(GroupsController))]
    [InlineData(typeof(GroupMembersController))]
    [InlineData(typeof(PositionsController))]
    public void Controller_RequiresAnAuthenticatedUser(Type controllerType)
    {
        var authorize = controllerType
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Null(authorize.Policy);
    }

    [Theory]
    [InlineData(nameof(DepartmentsController.Export), false)]
    [InlineData(nameof(DepartmentsController.Import), true)]
    [InlineData(nameof(DepartmentsController.DownloadImportTemplate), true)]
    public void DepartmentSpreadsheetActions_RequireTheExpectedPermissions(
        string actionName,
        bool requiresWritePermissions)
    {
        var controller = typeof(DepartmentsController);
        var action = controller.GetMethod(actionName)!;
        var policies = controller.GetCustomAttributes<AuthorizeAttribute>()
            .Concat(action.GetCustomAttributes<AuthorizeAttribute>())
            .Select(attribute => attribute.Policy)
            .Order()
            .ToArray();

        string[] expected = requiresWritePermissions
            ? ["permission:departments.create", "permission:departments.read", "permission:departments.update"]
            : ["permission:departments.read"];
        Assert.Equal(expected, policies);
    }

    [Theory]
    [InlineData("permission:groups.read", "groups.read")]
    [InlineData("permission:groups.manage", "groups.manage")]
    [InlineData("permission:positions.read", "positions.read")]
    [InlineData("permission:positions.manage", "positions.manage")]
    public async Task PermissionPolicy_DeniesAnonymousUsers(
        string policyName,
        string permissionCode)
    {
        var provider = new PermissionPolicyProvider(
            Options.Create(new AuthorizationOptions()));

        var policy = await provider.GetPolicyAsync(policyName);

        Assert.NotNull(policy);
        Assert.Contains(
            policy.Requirements,
            requirement => requirement is DenyAnonymousAuthorizationRequirement);
        Assert.Contains(
            policy.Requirements,
            requirement =>
                requirement is PermissionRequirement permission &&
                permission.PermissionCode == permissionCode);
    }

    [Theory]
    [InlineData("groups.read")]
    [InlineData("groups.manage")]
    [InlineData("positions.read")]
    [InlineData("positions.manage")]
    public async Task AnonymousUser_DoesNotSatisfyOrganizationPermissions(
        string permissionCode)
    {
        var context = new AuthorizationHandlerContext(
            [new PermissionRequirement(permissionCode)],
            new ClaimsPrincipal(new ClaimsIdentity()),
            resource: null);

        await new PermissionAuthorizationHandler().HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Theory]
    [InlineData("groups.read")]
    [InlineData("groups.manage")]
    [InlineData("positions.read")]
    [InlineData("positions.manage")]
    public async Task GlobalReadOnlyUser_DoesNotSatisfyOrganizationPermissions(
        string permissionCode)
    {
        var claims = new[]
        {
            new Claim("permission", AccessPermissions.DataGlobalRead)
        };

        var context = new AuthorizationHandlerContext(
            [new PermissionRequirement(permissionCode)],
            new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")),
            resource: null);

        await new PermissionAuthorizationHandler().HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    private static void AssertActionPolicy(
        Type controllerType,
        string actionName,
        string expectedPolicy)
    {
        var action = controllerType.GetMethod(
            actionName,
            BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(expectedPolicy, authorize.Policy);
    }
}
