namespace Fulfillment.Application.Exceptions;

/// <summary>
/// Raised when a fulfillment write conflicts with concurrent processing or
/// reuses an idempotency key with a different payload. Controllers translate
/// this to HTTP 409 Conflict.
/// </summary>
public sealed class FulfillmentConflictException(string message) : Exception(message);
