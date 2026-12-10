using Identity.Application.DTOs.Users;
using Identity.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController]
[Route("api/identity/roles/{roleId}/users")]
public sealed class RoleUsersController(
    IUserRoleService userRoleService) : ControllerBase
{
    [Authorize(Policy = "permission:identity.users.roles.manage")]
    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<UserResponse>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyCollection<UserResponse>>> GetUsers(
        Guid roleId,
        CancellationToken cancellationToken)
    {
        try
        {
            var users = await userRoleService.GetUsersForRoleAsync(
                roleId, cancellationToken);

            return Ok(users);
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
