using BuildingBlocks.Application.Security;

namespace InventoryManagement.UnitTests.Identity;

public class AccessContextTests
{
    [Fact]
    public void HasGlobalAccess_IsTrueWhenGlobalReadPermissionIsGranted()
    {
        // Arrange
        var context = CreateContext(
            "requisitions.read",
            AccessPermissions.DataGlobalRead);

        // Assert
        Assert.True(context.HasGlobalAccess);
    }

    [Fact]
    public void HasGlobalAccess_IsCaseInsensitive()
    {
        // Arrange
        var context = CreateContext("DATA.GLOBAL.READ");

        // Assert
        Assert.True(context.HasGlobalAccess);
    }

    [Fact]
    public void HasGlobalAccess_IsFalseWithoutTheGlobalPermission()
    {
        // Arrange
        var context = CreateContext(
            "requisitions.read",
            "identity.users.manage");

        // Assert
        Assert.False(context.HasGlobalAccess);
    }

    [Fact]
    public void HasGlobalAccess_IsFalseWhenNoPermissionsAreGranted()
    {
        // Arrange
        var context = CreateContext();

        // Assert
        Assert.False(context.HasGlobalAccess);
        Assert.Null(context.DepartmentId);
    }

    [Fact]
    public void HasPermission_IsCaseInsensitive()
    {
        // Arrange
        var context = CreateContext("Requisitions.Read");

        // Assert
        Assert.True(context.HasPermission("requisitions.read"));
        Assert.False(context.HasPermission("requisitions.approve"));
        Assert.False(context.HasPermission(" "));
        Assert.False(context.HasPermission(string.Empty));
    }

    private static AccessContext CreateContext(
        params string[] permissions)
    {
        return new AccessContext(
            Guid.NewGuid(),
            Guid.NewGuid(),
            departmentId: null,
            permissions);
    }
}
