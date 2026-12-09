using Microsoft.EntityFrameworkCore;
using Navigation.Infrastructure.Persistence;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Navigation;

internal static class NavigationTestContexts
{
    public static (
        NavigationDbContext Navigation,
        OrganizationDbContext Organization) Create()
    {
        var navigationOptions =
            new DbContextOptionsBuilder<NavigationDbContext>()
                .UseInMemoryDatabase($"navigation-{Guid.NewGuid():N}")
                .Options;

        var organizationOptions =
            new DbContextOptionsBuilder<OrganizationDbContext>()
                .UseInMemoryDatabase($"organization-{Guid.NewGuid():N}")
                .Options;

        return (
            new NavigationDbContext(navigationOptions),
            new OrganizationDbContext(organizationOptions));
    }

    public static async Task<(Group Group, Guid EmployeeId)> SeedActiveGroupAsync(
        OrganizationDbContext organization,
        string code = "ADMIN",
        string name = "Admin Full Access")
    {
        var group = new Group(code, name);
        var employeeId = Guid.NewGuid();

        organization.Groups.Add(group);
        organization.GroupMembers.Add(
            new GroupMember(group.Id, employeeId));

        await organization.SaveChangesAsync();

        return (group, employeeId);
    }
}
