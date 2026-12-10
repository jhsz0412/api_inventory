using System.ComponentModel.DataAnnotations;

namespace Identity.Application.DTOs.UserRoles;

public sealed class ReplaceUserRolesRequest
{
    [Required]
    public IReadOnlyCollection<Guid> RoleIds { get; init; } = [];
}
