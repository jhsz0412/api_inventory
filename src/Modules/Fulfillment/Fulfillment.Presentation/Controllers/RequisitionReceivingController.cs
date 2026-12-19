using Fulfillment.Application.DTOs;
using Fulfillment.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Fulfillment.Presentation.Controllers;

[ApiController]
[Route("api/requisitions/{requisitionId:guid}/receiving")]
[Authorize(Policy = "permission:requisitions.read")]
public sealed class RequisitionReceivingController(FulfillmentReceivingService receiving) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<RequisitionReceiptDelivery>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult> List(Guid requisitionId, CancellationToken token) =>
        ReceivingController.ExecuteReceivingAsync(async () =>
            Ok(await receiving.GetRequisitionDeliveriesAsync(requisitionId, token)));

    [HttpPost("{deliveryId:guid}/receipts")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<ActionResult> Confirm(Guid requisitionId, Guid deliveryId,
        ConfirmRequisitionReceiptRequest request, CancellationToken token) =>
        ReceivingController.ExecuteReceivingAsync(async () =>
        {
            await receiving.ConfirmRequisitionReceiptAsync(requisitionId, deliveryId, request, token);
            return NoContent();
        });
}
