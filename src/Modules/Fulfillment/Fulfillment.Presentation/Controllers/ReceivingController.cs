using Fulfillment.Application.DTOs;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Fulfillment.Presentation.Controllers;

[ApiController]
[Route("api/fulfillment/receiving")]
[Authorize(Policy = "permission:fulfillment.read")]
public sealed class ReceivingController(FulfillmentReceivingService receiving) : ControllerBase
{
    [HttpGet]
    public Task<ActionResult<IReadOnlyList<ReceivingDeliverySummary>>> List(CancellationToken token) =>
        ExecuteAsync(() => receiving.GetListAsync(token));

    [HttpGet("{deliveryId:guid}")]
    public Task<ActionResult<ReceivingDeliveryDetails>> Get(Guid deliveryId, CancellationToken token) =>
        ExecuteAsync(() => receiving.GetByIdAsync(deliveryId, token));

    [HttpGet("receivers")]
    [Authorize(Policy = "permission:fulfillment.receive")]
    public Task<ActionResult<IReadOnlyList<Fulfillment.Application.Contracts.ReceivingEmployee>>> Receivers(
        CancellationToken token) =>
        ExecuteAsync(() => receiving.GetReceiversAsync(token));

    [HttpPost("{deliveryId:guid}/receipts")]
    [Authorize(Policy = "permission:fulfillment.receive")]
    public Task<ActionResult<ReceivingDeliveryDetails>> Receive(
        Guid deliveryId, ReceiveDeliveryRequest request, CancellationToken token) =>
        ExecuteAsync(() => receiving.ReceiveAsync(deliveryId, request, token));

    [HttpPost("/api/fulfillment/{fulfillmentId:guid}/receive")]
    [Authorize(Policy = "permission:fulfillment.receive")]
    public Task<ActionResult<ReceivingDeliveryDetails>> ReceiveForFulfillment(
        Guid fulfillmentId, ReceiveDeliveryRequest request, CancellationToken token) =>
        ExecuteAsync(() => receiving.ReceiveAsync(request.DeliveryId ?? Guid.Empty, request, token, fulfillmentId));

    [HttpPost("{deliveryId:guid}/exceptions")]
    [Authorize(Policy = "permission:fulfillment.receive")]
    public Task<ActionResult<ReceivingDeliveryDetails>> ReportException(
        Guid deliveryId, RecordReceivingExceptionRequest request, CancellationToken token) =>
        ExecuteAsync(() => receiving.RecordExceptionAsync(deliveryId, request, token));

    [HttpPatch("{deliveryId:guid}/exceptions/{exceptionId:guid}/review")]
    [Authorize(Policy = "permission:fulfillment.receive")]
    public Task<ActionResult<ReceivingDeliveryDetails>> Review(
        Guid deliveryId, Guid exceptionId, ReviewReceivingExceptionRequest request, CancellationToken token) =>
        ExecuteAsync(() => receiving.ReviewExceptionAsync(deliveryId, exceptionId, request, token));

    [HttpPatch("{deliveryId:guid}/exceptions/{exceptionId:guid}/resolve")]
    [Authorize(Policy = "permission:fulfillment.receive")]
    public Task<ActionResult<ReceivingDeliveryDetails>> Resolve(
        Guid deliveryId, Guid exceptionId, ResolveReceivingExceptionRequest request, CancellationToken token) =>
        ExecuteAsync(() => receiving.ResolveExceptionAsync(deliveryId, exceptionId, request, token));

    [HttpPost("{deliveryId:guid}/returns")]
    [Authorize(Policy = "permission:fulfillment.receive")]
    [Authorize(Policy = "permission:requisitions.returns.create")]
    public Task<ActionResult<ReceivingDeliveryDetails>> Return(
        Guid deliveryId, RecordDeliveryReturnRequest request, CancellationToken token) =>
        ExecuteAsync(() => receiving.ReturnAsync(deliveryId, request, token));

    private async Task<ActionResult<T>> ExecuteAsync<T>(Func<Task<T>> operation)
        => await ExecuteReceivingAsync(async () => Ok(await operation()));

    internal static async Task<ActionResult> ExecuteReceivingAsync(Func<Task<ActionResult>> operation)
    {
        try
        {
            return await operation();
        }
        catch (UnauthorizedAccessException ex) { return Error(StatusCodes.Status403Forbidden, ex); }
        catch (KeyNotFoundException ex) { return Error(StatusCodes.Status404NotFound, ex); }
        catch (ArgumentException ex) { return Error(StatusCodes.Status400BadRequest, ex); }
        catch (InvalidOperationException ex) { return Error(StatusCodes.Status409Conflict, ex); }
        catch (FulfillmentConflictException ex) { return Error(StatusCodes.Status409Conflict, ex); }
    }

    private static ObjectResult Error(int status, Exception exception) =>
        new(new { message = exception.Message }) { StatusCode = status };
}
