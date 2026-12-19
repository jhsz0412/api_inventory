using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Requisitions.Presentation.Controllers;

namespace InventoryManagement.UnitTests.Requisitions;

public class RequisitionsControllerAuthorizationTests
{
    [Theory]
    [InlineData(nameof(RequisitionsController.GetAll), "requisitions.read")]
    [InlineData(nameof(RequisitionsController.GetById), "requisitions.read")]
    [InlineData(nameof(RequisitionsController.GetSlip), "requisitions.read")]
    [InlineData(nameof(RequisitionsController.Create), "requisitions.create")]
    [InlineData(nameof(RequisitionsController.UpdateReceivedBy), "requisitions.update")]
    [InlineData(nameof(RequisitionsController.CreateIssuance), "requisitions.issue")]
    [InlineData(nameof(RequisitionsController.GetIssuances), "requisitions.issuances.read")]
    public void Actions_RequireExpectedPermissionPolicy(
        string actionName,
        string permission)
    {
        var action = typeof(RequisitionsController)
            .GetMethod(actionName, BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal($"permission:{permission}", authorize.Policy);
    }
}
