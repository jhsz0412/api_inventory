namespace BuildingBlocks.Application.Security;

/// <summary>
/// Describes the authenticated user for the current request.
/// </summary>
/// <remarks>
/// The department is resolved from Organization data for every request instead
/// of being taken from a JWT claim, so an employee transfer takes effect
/// without waiting for the access token to expire.
/// <para>
/// A <see cref="DepartmentId"/> of <see langword="null"/> means the user has no
/// department-scoped access. Consumers must treat it as "deny department-scoped
/// access", never as unrestricted access. Cross-department access is only
/// available when <see cref="HasGlobalAccess"/> is <see langword="true"/>.
/// </para>
/// </remarks>
public sealed class AccessContext
{
    public AccessContext(
        Guid userId,
        Guid employeeId,
        Guid? departmentId,
        IReadOnlyCollection<string> effectivePermissions,
        bool isSystemAdministrator = false)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException(
                "User ID is required.", nameof(userId));

        if (employeeId == Guid.Empty)
            throw new ArgumentException(
                "Employee ID is required.", nameof(employeeId));

        ArgumentNullException.ThrowIfNull(effectivePermissions);

        UserId = userId;
        EmployeeId = employeeId;
        DepartmentId = departmentId;
        IsSystemAdministrator = isSystemAdministrator;
        EffectivePermissions = effectivePermissions.ToArray();
        HasGlobalAccess = EffectivePermissions.Contains(
            AccessPermissions.DataGlobalRead,
            StringComparer.OrdinalIgnoreCase);
    }

    public Guid UserId { get; }

    public Guid EmployeeId { get; }

    public bool IsSystemAdministrator { get; }

    /// <summary>
    /// Current department of the employee, or <see langword="null"/> when the
    /// employee is inactive, missing, or has no active department.
    /// A <see langword="null"/> value means department-scoped access is denied;
    /// it never means unrestricted access.
    /// </summary>
    public Guid? DepartmentId { get; }

    /// <summary>
    /// Permission codes currently granted to the user through their roles.
    /// </summary>
    public IReadOnlyCollection<string> EffectivePermissions { get; }

    /// <summary>
    /// True when the user holds <see cref="AccessPermissions.DataGlobalRead"/>.
    /// Derived from the effective permissions so callers cannot grant global
    /// access independently of the permission itself.
    /// </summary>
    public bool HasGlobalAccess { get; }

    public bool HasPermission(string permissionCode)
    {
        if (string.IsNullOrWhiteSpace(permissionCode))
            return false;

        return EffectivePermissions.Contains(
            permissionCode,
            StringComparer.OrdinalIgnoreCase);
    }
}
