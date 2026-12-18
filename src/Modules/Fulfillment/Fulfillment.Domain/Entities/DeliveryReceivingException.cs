namespace Fulfillment.Domain.Entities;

public enum ReceivingDiscrepancyType
{
    MissingQuantity = 1,
    DamagedItem,
    IncorrectItem,
    IncorrectQuantity,
    DeliveryNotAccepted,
    Other
}

public enum ReceivingExceptionStatus
{
    Open = 1,
    UnderReview,
    Resolved
}

public sealed class DeliveryReceivingException
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid DeliveryId { get; init; }
    public required Guid DeliveryItemId { get; init; }
    public required Guid RequisitionId { get; init; }
    public required Guid RequestId { get; init; }
    public required ReceivingDiscrepancyType Type { get; init; }
    public required decimal ExpectedQuantity { get; init; }
    public required decimal ReceivedQuantity { get; init; }
    public required decimal DiscrepancyQuantity { get; init; }
    public required string Description { get; init; }
    public required Guid RecordedByEmployeeId { get; init; }
    public DateTime RecordedAtUtc { get; init; } = DateTime.UtcNow;
    public ReceivingExceptionStatus Status { get; private set; } = ReceivingExceptionStatus.Open;

    public Guid? ReviewRequestId { get; private set; }
    public Guid? ReviewedByEmployeeId { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }

    public Guid? ResolutionRequestId { get; private set; }
    public Guid? ResolvedByEmployeeId { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public string? ResolutionRemarks { get; private set; }
    public string? ActionTaken { get; private set; }
    public Guid? RelatedReturnId { get; private set; }

    public void StartReview(Guid requestId, Guid employeeId)
    {
        if (Status != ReceivingExceptionStatus.Open)
            throw new InvalidOperationException("Only an open exception can enter review.");

        Status = ReceivingExceptionStatus.UnderReview;
        ReviewRequestId = requestId;
        ReviewedByEmployeeId = employeeId;
        ReviewedAtUtc = DateTime.UtcNow;
    }

    public void Resolve(Guid requestId, Guid employeeId, string remarks, string actionTaken, Guid? returnId)
    {
        if (Status != ReceivingExceptionStatus.UnderReview)
            throw new InvalidOperationException("Only an exception under review can be resolved.");

        Status = ReceivingExceptionStatus.Resolved;
        ResolutionRequestId = requestId;
        ResolvedByEmployeeId = employeeId;
        ResolvedAtUtc = DateTime.UtcNow;
        ResolutionRemarks = remarks;
        ActionTaken = actionTaken;
        RelatedReturnId = returnId;
    }
}
