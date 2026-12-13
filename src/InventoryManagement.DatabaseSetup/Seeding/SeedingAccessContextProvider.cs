using BuildingBlocks.Application.Security;
using Identity.Application.Interfaces;

namespace InventoryManagement.DatabaseSetup.Seeding;

/// <summary>
/// Supplies the trusted internal access context used by DatabaseSetup.
/// </summary>
/// <remarks>
/// DatabaseSetup runs without an HTTP request, so no user is logged in.
/// Opening-stock seeding still calls the Inventory application service, which
/// fails closed when the access context is missing. This provider resolves the
/// seeded Administrator account and reports it as the seeding principal.
/// It is registered by DatabaseSetup only and is never used by the API host.
/// The department is left empty because Inventory data is shared and no
/// Inventory operation reads the caller's department.
/// </remarks>
internal sealed class SeedingAccessContextProvider(
    IUserRepository userRepository) : IAccessContextProvider
{
    private Task<AccessContext?>? _resolution;

    public Task<AccessContext?> GetAsync(
        CancellationToken cancellationToken = default)
    {
        _resolution ??= ResolveAsync(cancellationToken);

        return _resolution;
    }

    private async Task<AccessContext?> ResolveAsync(
        CancellationToken cancellationToken)
    {
        var user = await userRepository.FindByUserNameOrEmailAsync(
            IdentitySeeder.AdminUserName,
            cancellationToken);

        if (user is null || !user.IsActive)
        {
            return null;
        }

        return new AccessContext(
            user.Id,
            user.EmployeeId,
            departmentId: null,
            effectivePermissions: []);
    }
}
