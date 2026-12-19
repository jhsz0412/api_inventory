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
    [InlineData(nameof(RequisitionsController.AddItem), "requisitions.update")]
    [InlineData(nameof(RequisitionsController.AddItems), "requisitions.update")]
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

        Assert.Contains(action.GetCustomAttributes<AuthorizeAttribute>(),
            authorization => authorization.Policy == $"permission:{permission}");
    }

    [Theory]
    [InlineData(nameof(RequisitionsController.CreateIssuance))]
    [InlineData(nameof(RequisitionsController.Fulfill))]
    public void WarehouseActions_RequireOperationsPolicy(string actionName)
    {
        var action = typeof(RequisitionsController).GetMethod(actionName);
        Assert.NotNull(action);
        Assert.Contains(action.GetCustomAttributes<AuthorizeAttribute>(),
            authorization => authorization.Policy == "warehouse-operations");
    }
}
