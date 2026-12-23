using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace InventoryManagement.Api.Errors;

/// <summary>
/// Converts unhandled exceptions into consistent ProblemDetails responses.
/// Full details are only returned for known application exceptions; unexpected
/// failures return a generic 500 message and are logged with the trace id.
/// </summary>
public sealed class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException &&
            httpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation(
                "Request {Method} {Path} was canceled by the client.",
                httpContext.Request.Method,
                httpContext.Request.Path);

            httpContext.Response.StatusCode = 499; // Client Closed Request
            return true;
        }

        var mapping = MapException(exception);

        if (mapping.StatusCode >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(
                exception,
                "Unhandled exception while processing {Method} {Path}. TraceId: {TraceId}",
                httpContext.Request.Method,
                httpContext.Request.Path,
                httpContext.TraceIdentifier);
        }
        else
        {
            logger.LogWarning(
                exception,
                "Request failed with status {StatusCode} while processing {Method} {Path}. TraceId: {TraceId}",
                mapping.StatusCode,
                httpContext.Request.Method,
                httpContext.Request.Path,
                httpContext.TraceIdentifier);
        }

        httpContext.Response.StatusCode = mapping.StatusCode;

        var problemDetails = new ProblemDetails
        {
            Status = mapping.StatusCode,
            Title = mapping.Title,
            Detail = mapping.Detail,
            Instance = httpContext.Request.Path,
            Extensions = { ["traceId"] = httpContext.TraceIdentifier }
        };

        await httpContext.Response.WriteAsJsonAsync(
            problemDetails,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);

        return true;
    }

    private static ExceptionMapping MapException(Exception exception) =>
        exception switch
        {
            BadHttpRequestException badRequest => new(
                badRequest.StatusCode,
                "Bad request.",
                badRequest.Message),
            JsonException => new(
                StatusCodes.Status400BadRequest,
                "Bad request.",
                "The request body is not valid JSON."),
            ArgumentException argument => new(
                StatusCodes.Status400BadRequest,
                "Bad request.",
                argument.Message),
            UnauthorizedAccessException unauthorized => new(
                StatusCodes.Status403Forbidden,
                "Forbidden.",
                unauthorized.Message),
            KeyNotFoundException notFound => new(
                StatusCodes.Status404NotFound,
                "Not found.",
                notFound.Message),
            InvalidOperationException conflict => new(
                StatusCodes.Status409Conflict,
                "Conflict.",
                conflict.Message),
            _ => new(
                StatusCodes.Status500InternalServerError,
                "Internal server error.",
                "An unexpected error occurred.")
        };

    private readonly record struct ExceptionMapping(
        int StatusCode,
        string Title,
        string Detail);
}
