using Approvals.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Approvals.Presentation.Controllers;

/// <summary>
/// Read-only approval state for a requisition.
///
/// Approval decisions are intentionally NOT exposed here. They go through
/// POST /api/requisitions/{id}/approve and /reject in the API host, which use
/// RequisitionApprovalCoordinator to keep the requisition status and the
/// approval process in sync.
/// </summary>
[ApiController]
[Route("api/approvals/requisitions")]
[Authorize]
public sealed class RequisitionApprovalsController(
    IRequisitionApprovalService approvalService) : ControllerBase
{
    [HttpGet("{requisitionId:guid}")]
    [Authorize(Policy = "permission:requisitions.read")]
    public async Task<IActionResult> Get(
        Guid requisitionId, CancellationToken cancellationToken)
    {
        var result = await approvalService.GetByRequisitionIdAsync(
            requisitionId, cancellationToken);

        return result is null ? NotFound() : Ok(result);
    }
}
