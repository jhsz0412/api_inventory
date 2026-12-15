using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Search.Application.DTOs;
using Search.Application.Interfaces;

namespace Search.Presentation.Controllers;

[ApiController]
[Route("api/search")]
[Authorize]
public sealed class SearchController(ISearchService searchService) : ControllerBase
{
    public const int DefaultLimit = 10;
    public const int MaximumLimit = 25;
    public const int MinimumQueryLength = 2;
    public const int MaximumQueryLength = 100;

    [HttpGet]
    [ProducesResponseType(typeof(SearchResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SearchResponse>> Search(
        [FromQuery] string? q,
        [FromQuery] int limit = DefaultLimit,
        CancellationToken cancellationToken = default)
    {
        var query = q?.Trim() ?? string.Empty;

        if (query.Length < MinimumQueryLength)
        {
            return BadRequest(new
            {
                message =
                    $"Search query must be at least {MinimumQueryLength} characters."
            });
        }

        if (query.Length > MaximumQueryLength)
        {
            return BadRequest(new
            {
                message =
                    $"Search query cannot exceed {MaximumQueryLength} characters."
            });
        }

        if (limit < 1 || limit > MaximumLimit)
        {
            return BadRequest(new
            {
                message = $"Limit must be between 1 and {MaximumLimit}."
            });
        }

        var result = await searchService.SearchAsync(
            query,
            limit,
            cancellationToken);

        return Ok(result);
    }
}
