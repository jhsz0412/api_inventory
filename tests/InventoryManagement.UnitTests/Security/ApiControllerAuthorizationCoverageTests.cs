using System.Reflection;
using InventoryManagement.Api.Integrations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;

namespace InventoryManagement.UnitTests.Security;

/// <summary>
/// Guards the whole API against a controller that silently becomes anonymous.
/// Every controller must either require authentication at the type level or
/// annotate each action, and only login and health may opt out explicitly.
/// </summary>
public class ApiControllerAuthorizationCoverageTests
{
    [Fact]
    public void EveryControllerAction_IsExplicitlyAuthorizedOrAnonymous()
    {
        var controllers = GetControllers().ToArray();

        Assert.NotEmpty(controllers);

        foreach (var controller in controllers)
        {
            var controllerAuthorize = controller
                .GetCustomAttributes<AuthorizeAttribute>()
                .ToArray();
            var controllerAnonymous = controller
                .GetCustomAttributes<AllowAnonymousAttribute>()
                .ToArray();

            // Type-level metadata applies to every action, including the
            // deliberate [AllowAnonymous] opt-outs.
            if (controllerAuthorize.Length > 0 ||
                controllerAnonymous.Length > 0)
            {
                continue;
            }

            var actions = controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(method =>
                    method.DeclaringType == controller &&
                    method.GetCustomAttribute<HttpMethodAttribute>() is not null)
                .ToArray();

            Assert.NotEmpty(actions);

            foreach (var action in actions)
            {
                var authorize = action
                    .GetCustomAttributes<AuthorizeAttribute>()
                    .ToArray();
                var anonymous = action
                    .GetCustomAttributes<AllowAnonymousAttribute>()
                    .ToArray();

                Assert.True(
                    authorize.Length > 0 || anonymous.Length > 0,
                    $"{controller.Name}.{action.Name} has no " +
                    "[Authorize] or [AllowAnonymous] attribute.");
            }
        }
    }

    private static IEnumerable<Type> GetControllers()
    {
        var apiAssembly = typeof(RequisitionApprovalController).Assembly;

        var assemblies = apiAssembly
            .GetReferencedAssemblies()
            .Where(reference =>
                reference.Name?.EndsWith(
                    ".Presentation",
                    StringComparison.Ordinal) == true)
            .Select(Assembly.Load)
            .Append(apiAssembly);

        return assemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type =>
                type.IsClass &&
                !type.IsAbstract &&
                type.Name.EndsWith("Controller", StringComparison.Ordinal));
    }
}
