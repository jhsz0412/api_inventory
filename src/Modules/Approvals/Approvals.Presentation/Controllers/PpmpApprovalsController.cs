using Approvals.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Approvals.Presentation.Controllers;

[ApiController]
[Route("api/approvals/ppmps")]
[Authorize]
public sealed class PpmpApprovalsController(
    IPpmpApprovalService approvalService) : ControllerBase
{
    /// <summary>
    /// Returns the PPMP approval process for the PPMP detail page, so the
    /// screen can show the current approver and only offer decisions to the
    /// employee whose turn it is.
    /// </summary>
    [HttpGet("{ppmpId:guid}")]
    [Authorize(Policy = "permission:planning.ppmp.read")]
    public async Task<IActionResult> Get(
        Guid ppmpId,
        CancellationToken cancellationToken)
    {
        var approval = await approvalService.GetByPpmpIdAsync(
            ppmpId, cancellationToken);

        return approval is null ? NotFound() : Ok(approval);
    }
}
