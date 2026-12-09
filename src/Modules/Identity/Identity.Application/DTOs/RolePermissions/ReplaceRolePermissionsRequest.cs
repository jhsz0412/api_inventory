using System.ComponentModel.DataAnnotations;

namespace Identity.Application.DTOs.RolePermissions;

public sealed class ReplaceRolePermissionsRequest
{
    [Required]
    public IReadOnlyCollection<Guid> PermissionIds { get; init; } = [];
}
