using Approvals.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Approvals.Presentation.Controllers;

/// <summary>
/// Read-only workflow audit history. Audit records are append-only; there are
/// intentionally no update or delete endpoints.
/// </summary>
[ApiController]
[Route("api/approvals/workflows/{workflowId:guid}/audit")]
[Authorize]
public sealed class ApprovalWorkflowAuditController(
    IApprovalAuditService auditService) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "permission:approvals.workflows.read")]
    public async Task<IActionResult> Get(
        Guid workflowId,
        CancellationToken cancellationToken)
    {
        return Ok(await auditService.GetByWorkflowIdAsync(
            workflowId, cancellationToken));
    }
}
