using Identity.Application.DTOs.Permissions;
using Identity.Application.DTOs.RolePermissions;
using Identity.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController]
[Route("api/identity/roles/{roleId}/permissions")]
public sealed class RolePermissionsController(
    IRolePermissionService rolePermissionService) : ControllerBase
{
    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpPost]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<PermissionResponse>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyCollection<PermissionResponse>>>
        Assign(
            Guid roleId,
            [FromBody] AssignPermissionsToRoleRequest request,
            CancellationToken cancellationToken)
    {
        try
        {
            var permissions =
                await rolePermissionService.AssignPermissionsAsync(
                    roleId,
                    request.PermissionIds,
                    cancellationToken);

            return Ok(permissions);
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

    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpPut]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<PermissionResponse>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyCollection<PermissionResponse>>>
        Replace(
            Guid roleId,
            [FromBody] ReplaceRolePermissionsRequest request,
            CancellationToken cancellationToken)
    {
        try
        {
            var permissions =
                await rolePermissionService.ReplacePermissionsAsync(
                    roleId,
                    request.PermissionIds,
                    cancellationToken);

            return Ok(permissions);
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

    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<PermissionResponse>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyCollection<PermissionResponse>>>
        GetPermissions(
            Guid roleId,
            CancellationToken cancellationToken)
    {
        try
        {
            var permissions =
                await rolePermissionService.GetPermissionsAsync(
                    roleId, cancellationToken);

            return Ok(permissions);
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

    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpDelete]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<PermissionResponse>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyCollection<PermissionResponse>>>
        RemoveAll(
            Guid roleId,
            CancellationToken cancellationToken)
    {
        try
        {
            var permissions =
                await rolePermissionService.RemoveAllPermissionsAsync(
                    roleId, cancellationToken);

            return Ok(permissions);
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

    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpDelete("{permissionId:guid}")]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<PermissionResponse>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyCollection<PermissionResponse>>>
        Remove(
            Guid roleId,
            Guid permissionId,
            CancellationToken cancellationToken)
    {
        try
        {
            var permissions =
                await rolePermissionService.RemovePermissionAsync(
                    roleId, permissionId, cancellationToken);

            return Ok(permissions);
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
