using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Requisitions.Presentation.Controllers;

namespace InventoryManagement.UnitTests.Requisitions;

public class IssuancesControllerAuthorizationTests
{
    [Fact]
    public void GetById_RequiresIssuanceReadPermission()
    {
        var action = typeof(IssuancesController)
            .GetMethod(
                nameof(IssuancesController.GetById),
                BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(action);

        var authorize = action.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(
            "permission:requisitions.issuances.read",
            authorize.Policy);
    }
}
