namespace Approvals.Domain.Exceptions;

/// <summary>
/// Thrown when an employee attempts to decide an approval step that is not
/// currently assigned to them. This is an authorization failure, not a
/// validation failure, so the API maps it to HTTP 403.
/// </summary>
public sealed class ApprovalAuthorizationException : Exception
{
    public ApprovalAuthorizationException(string message)
        : base(message)
    {
    }
}
