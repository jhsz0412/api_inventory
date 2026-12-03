namespace Approvals.Application.Exceptions;

/// <summary>
/// Thrown when two requests try to change the same approval at the same time,
/// or when a duplicate approval is created concurrently. The API maps this to
/// HTTP 409 Conflict so the client can reload and retry.
/// </summary>
public sealed class ApprovalConflictException : Exception
{
    public ApprovalConflictException(
        string message,
        Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
