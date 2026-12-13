using BuildingBlocks.Application.Security;

namespace InventoryManagement.IntegrationTests;

/// <summary>
/// Builds access contexts for Inventory integration tests.
/// Inventory records are shared operational data, so a department is optional
/// and no global-read permission is required to touch them.
/// </summary>
internal static class InventoryAccessTestData
{
    public static readonly Guid UserId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");

    public static readonly Guid EmployeeId =
        Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static readonly Guid DepartmentId =
        Guid.Parse("33333333-3333-3333-3333-333333333333");

    public static AccessContext CreateContext(
        Guid? departmentId = null,
        params string[] permissions)
    {
        return new AccessContext(
            UserId,
            EmployeeId,
            departmentId ?? DepartmentId,
            permissions);
    }

    public static IAccessContextProvider Provider(
        params string[] permissions)
    {
        return new FixedAccessContextProvider(
            CreateContext(null, permissions));
    }

    public static IAccessContextProvider MissingContextProvider()
    {
        return new FixedAccessContextProvider(null);
    }

    private sealed class FixedAccessContextProvider(
        AccessContext? accessContext) : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(accessContext);
        }
    }
}
