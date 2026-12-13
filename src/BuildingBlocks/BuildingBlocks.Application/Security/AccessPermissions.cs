namespace BuildingBlocks.Application.Security;

/// <summary>
/// Permission codes that have cross-cutting meaning for the application.
/// </summary>
public static class AccessPermissions
{
    /// <summary>
    /// Allows a user to read data from every department.
    /// This permission only affects data visibility; it does not grant
    /// any functional permission.
    /// </summary>
    public const string DataGlobalRead = "data.global.read";
}
