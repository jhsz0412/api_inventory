using Identity.Application.DTOs.Users;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using BuildingBlocks.Application.Spreadsheets;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;

namespace Identity.Presentation.Controllers;

[ApiController]
[Route("api/identity/users")]
public sealed class UsersController(
    IUserService userService,
    IRevokedTokenRepository revokedTokenRepository,
    UserSessionService sessions,
    IConfiguration configuration) : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:identity.users.manage")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Export(
        [FromServices] IdentitySpreadsheetService spreadsheet,
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        SpreadsheetActions.ExportAsync(this, () =>
            spreadsheet.ExportAsync(IdentityWorkbook.Users, search, status, cancellationToken));

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:identity.users.manage")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate([FromServices] IdentitySpreadsheetService spreadsheet) =>
        SpreadsheetActions.Download(this, spreadsheet.CreateTemplate(IdentityWorkbook.Users));

    [HttpPost("import")]
    [Authorize(Policy = "permission:identity.users.manage")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(SettingsImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Import(
        [FromServices] IdentitySpreadsheetService spreadsheet,
        IFormFile? file,
        CancellationToken cancellationToken) =>
        SpreadsheetActions.ImportAsync(this, file, stream => spreadsheet.ImportAsync(IdentityWorkbook.Users, stream, cancellationToken));

    public const string SessionCorsPolicy = "FrontendSession";
    private const string RefreshCookie = "__Secure-InventoryRefresh";
    private const string BrowserSessionHeader = "X-Inventory-Session";
    private const string SessionIdHeader = "X-Inventory-Session-Id";

    [Authorize(Policy = "permission:identity.users.manage")]
    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<UserResponse>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<UserResponse>>> GetAll(
        CancellationToken cancellationToken)
    {
        var users = await userService.GetAllAsync(cancellationToken);
        return Ok(users);
    }

    [Authorize(Policy = "permission:identity.users.manage")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var user = await userService.GetByIdAsync(id, cancellationToken);
        return user is null ? NotFound() : Ok(user);
    }

    [Authorize(Policy = "permission:identity.users.manage")]
    [HttpPost]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserResponse>> Create(
    [FromBody] CreateUserRequest request,
    CancellationToken cancellationToken)
    {
        try
        {
            var user = await userService.CreateAsync(request, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, user);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [Authorize(Policy = "permission:identity.users.manage")]
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserResponse>> Update(
        Guid id,
        [FromBody] UpdateUserRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var user = await userService.UpdateAsync(
                id, request, cancellationToken);

            return user is null ? NotFound() : Ok(user);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [Authorize(Policy = "permission:identity.users.manage")]
    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStatus(
        Guid id,
        [FromBody] UpdateUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await userService.SetStatusAsync(
            id, request.IsActive, cancellationToken);

        return updated ? NoContent() : NotFound();
    }

    [Authorize]
    [HttpPost("/api/identity/me/change-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        try
        {
            await userService.ChangePasswordAsync(
                userId, request, cancellationToken);

            return NoContent();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return Unauthorized(new { message = exception.Message });
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [AllowAnonymous]
    [EnableCors(SessionCorsPolicy)]
    [EnableRateLimiting("auth")]
    [HttpPost("/api/identity/login")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login(
    [FromBody] LoginRequest request,
    CancellationToken cancellationToken)
    {
        try
        {
            var tokens = await userService.LoginAsync(
                request,
                cancellationToken);

            if (IsBrowserSessionRequest)
            {
                await sessions.RevokeByRefreshTokenAsync(
                    Request.Cookies[RefreshCookie], null, cancellationToken);
                WriteRefreshCookie(tokens);
            }

            return Ok(tokens.Response);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(new
            {
                message = "Invalid username/email or password."
            });
        }
    }

    [AllowAnonymous]
    [EnableCors(SessionCorsPolicy)]
    [EnableRateLimiting("auth")]
    [HttpPost("/api/identity/refresh")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LoginResponse>> Refresh(CancellationToken cancellationToken)
    {
        if (!IsBrowserSessionRequest) return Unauthorized();

        var (tokens, retry) = await sessions.RefreshAsync(
            Request.Cookies[RefreshCookie], GetExpectedSessionId(), cancellationToken);
        if (retry) return Conflict(new { message = "Session renewal is already in progress." });
        if (tokens is null) return Unauthorized(new { message = "Your session has ended. Please sign in again." });

        WriteRefreshCookie(tokens);
        return Ok(tokens.Response);
    }

    [Authorize]
    [HttpPost("/api/identity/session/activity")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RecordActivity(CancellationToken cancellationToken)
    {
        if (!TryGetAccessSession(out var sessionId, out var userId))
            return Unauthorized();

        var idleExpiresAtUtc = await sessions.RecordActivityAsync(
            sessionId, userId, User.FindFirstValue("sstamp"), cancellationToken);
        return idleExpiresAtUtc is null ? Unauthorized() : Ok(new { idleExpiresAtUtc });
    }

    [Authorize]
    [HttpGet("/api/identity/me")]
    public IActionResult GetCurrentUser()
    {
        return Ok(new
        {
            Id = User.FindFirstValue(ClaimTypes.NameIdentifier)
                 ?? User.FindFirstValue("sub"),
            EmployeeId = User.FindFirstValue("employeeId"),
            UserName = User.Identity?.Name,
            Email = User.FindFirstValue(ClaimTypes.Email)
        });
    }



    [AllowAnonymous]
    [EnableCors(SessionCorsPolicy)]
    [HttpPost("/api/identity/logout")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout(
        CancellationToken cancellationToken)
    {
        var expected = GetExpectedSessionId();
        var hasAccessSession = TryGetAccessSession(out var sessionId, out var userId);
        var cookie = Request.Cookies[RefreshCookie];
        var clearCookie = false;

        if (hasAccessSession && (!expected.HasValue || expected == sessionId))
        {
            await sessions.RevokeByAccessTokenAsync(sessionId, userId, cancellationToken);
            clearCookie = IsBrowserSessionRequest &&
                cookie?.StartsWith($"{sessionId:N}.", StringComparison.Ordinal) == true;
        }
        else if (IsBrowserSessionRequest)
        {
            clearCookie = await sessions.RevokeByRefreshTokenAsync(cookie, expected, cancellationToken);
        }
        else if (User.Identity?.IsAuthenticated != true)
        {
            return Unauthorized();
        }

        // Bearer tokens issued before session renewal was deployed still use jti revocation.
        if (!hasAccessSession && User.Identity?.IsAuthenticated == true &&
            User.FindFirstValue("jti") is { } tokenId &&
            long.TryParse(User.FindFirstValue("exp"), out var expiry))
        {
            await revokedTokenRepository.RevokeAsync(
                tokenId, DateTimeOffset.FromUnixTimeSeconds(expiry), cancellationToken);
        }

        if (clearCookie) Response.Cookies.Delete(RefreshCookie, CreateCookieOptions());

        return Ok(new { message = "Logged out successfully." });
    }

    private bool IsBrowserSessionRequest => Request.Headers[BrowserSessionHeader] == "1";

    private Guid? GetExpectedSessionId()
    {
        if (!Request.Headers.TryGetValue(SessionIdHeader, out var value)) return null;
        return Guid.TryParse(value, out var id) ? id : Guid.Empty;
    }

    private bool TryGetAccessSession(out Guid sessionId, out Guid userId)
    {
        sessionId = default;
        userId = default;
        return User.Identity?.IsAuthenticated == true &&
            Guid.TryParse(User.FindFirstValue(UserSessionService.SessionClaim), out sessionId) &&
            Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out userId);
    }

    private void WriteRefreshCookie(SessionTokens tokens)
    {
        var options = CreateCookieOptions();
        options.Expires = tokens.Response.SessionExpiresAtUtc;
        Response.Cookies.Append(RefreshCookie, tokens.RefreshToken, options);
    }

    private CookieOptions CreateCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = configuration.GetValue<bool>("Identity:AllowCrossSiteRefreshCookie")
            ? SameSiteMode.None
            : SameSiteMode.Lax,
        Path = "/api/identity"
    };
}
