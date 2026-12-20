namespace Approvals.Application.DTOs.Approvals;

public sealed class ApprovalActionRequest
{
    public Guid? ApprovalId { get; init; }

    public string? Comments { get; init; }
}