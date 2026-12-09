using System.ComponentModel.DataAnnotations;

namespace Identity.Application.DTOs.RolePermissions;

public sealed class AssignPermissionsToRoleRequest
{
    [Required]
    public IReadOnlyCollection<Guid> PermissionIds { get; init; } = [];
}
