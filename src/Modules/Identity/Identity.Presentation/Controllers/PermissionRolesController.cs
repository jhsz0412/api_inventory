using Identity.Application.DTOs.Roles;
using Identity.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController]
[Route("api/identity/permissions/{permissionId}/roles")]
public sealed class PermissionRolesController(
    IRolePermissionService rolePermissionService) : ControllerBase
{
    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<RoleResponse>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyCollection<RoleResponse>>>
        GetRoles(
            Guid permissionId,
            CancellationToken cancellationToken)
    {
        try
        {
            var roles =
                await rolePermissionService.GetRolesForPermissionAsync(
                    permissionId, cancellationToken);

            return Ok(roles);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }
}
