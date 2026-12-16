using Fulfillment.Domain.Enums;

namespace Fulfillment.Domain.Entities;

/// <summary>
/// Centralized fulfillment record for one fully approved requisition. It is
/// created when an authorized processing employee accepts the requisition. A
/// requisition can have at most one record (enforced by a unique index).
/// </summary>
public sealed class FulfillmentRecord
{
    public Guid Id { get; private set; }

    public Guid RequisitionId { get; private set; }

    public string RequisitionNumber { get; private set; } = string.Empty;

    public Guid RequestingDepartmentId { get; private set; }

    public Guid RequestedByEmployeeId { get; private set; }

    public Guid ProcessingDepartmentId { get; private set; }

    public DateTime FinalApprovedAtUtc { get; private set; }

    public FulfillmentStatus Status { get; private set; } = FulfillmentStatus.Accepted;

    private FulfillmentStatus? _statusBeforeHold;

    public Guid AcceptedByEmployeeId { get; private set; }

    public DateTime AcceptedAtUtc { get; private set; }

    public Guid? VerifiedByEmployeeId { get; private set; }

    public DateTime? VerifiedAtUtc { get; private set; }

    public Guid? ReceivedByEmployeeId { get; private set; }

    public DateTime? LastReceivedAtUtc { get; private set; }

    public DateTime? CompletedAtUtc { get; private set; }

    public string? HoldReason { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<FulfillmentItem> Items => _items.AsReadOnly();

    public IReadOnlyCollection<FulfillmentEvent> Events => _events.AsReadOnly();

    private readonly List<FulfillmentItem> _items = [];

    private readonly List<FulfillmentEvent> _events = [];

    private FulfillmentRecord()
    {
    }

    public FulfillmentRecord(
        Guid requisitionId,
        string requisitionNumber,
        Guid requestingDepartmentId,
        Guid requestedByEmployeeId,
        Guid processingDepartmentId,
        DateTime finalApprovedAtUtc,
        Guid acceptedByEmployeeId,
        IEnumerable<(Guid RequisitionItemId, Guid InventoryItemId, decimal ApprovedQuantity)> items)
    {
        if (requisitionId == Guid.Empty)
            throw new ArgumentException("Requisition is required.", nameof(requisitionId));

        if (string.IsNullOrWhiteSpace(requisitionNumber))
            throw new ArgumentException(
                "Requisition number is required.",
                nameof(requisitionNumber));

        if (requestingDepartmentId == Guid.Empty)
            throw new ArgumentException(
                "Requesting department is required.",
                nameof(requestingDepartmentId));

        if (requestedByEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "Requesting employee is required.",
                nameof(requestedByEmployeeId));

        if (processingDepartmentId == Guid.Empty)
            throw new ArgumentException(
                "Processing department is required.",
                nameof(processingDepartmentId));

        if (finalApprovedAtUtc == default)
            throw new ArgumentException(
                "Final approval timestamp is required.",
                nameof(finalApprovedAtUtc));

        if (acceptedByEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "Accepting employee is required.",
                nameof(acceptedByEmployeeId));

        ArgumentNullException.ThrowIfNull(items);

        var itemList = items.ToList();

        if (itemList.Count == 0)
            throw new ArgumentException(
                "A fulfillment record requires at least one requisition item.",
                nameof(items));

        var now = DateTime.UtcNow;

        Id = Guid.NewGuid();
        RequisitionId = requisitionId;
        RequisitionNumber = requisitionNumber.Trim();
        RequestingDepartmentId = requestingDepartmentId;
        RequestedByEmployeeId = requestedByEmployeeId;
        ProcessingDepartmentId = processingDepartmentId;
        FinalApprovedAtUtc = finalApprovedAtUtc;
        AcceptedByEmployeeId = acceptedByEmployeeId;
        AcceptedAtUtc = now;
        Status = FulfillmentStatus.Accepted;
        CreatedAtUtc = now;
        UpdatedAtUtc = now;

        foreach (var item in itemList)
        {
            _items.Add(new FulfillmentItem(
                Id,
                item.RequisitionItemId,
                item.InventoryItemId,
                item.ApprovedQuantity));
        }
    }

    public FulfillmentItem GetItem(Guid requisitionItemId)
    {
        return _items.FirstOrDefault(item => item.RequisitionItemId == requisitionItemId)
            ?? throw new KeyNotFoundException(
                $"Requisition item '{requisitionItemId}' is not part of this fulfillment record.");
    }

    public void AddEvent(FulfillmentEvent fulfillmentEvent)
    {
        ArgumentNullException.ThrowIfNull(fulfillmentEvent);

        if (fulfillmentEvent.FulfillmentRecordId != Id)
            throw new ArgumentException(
                "The event belongs to a different fulfillment record.",
                nameof(fulfillmentEvent));

        _events.Add(fulfillmentEvent);
        Touch();
    }

    /// <summary>
    /// Records prepared quantity for one item. Preparation never deducts
    /// inventory stock and never changes the approved quantity.
    /// </summary>
    public FulfillmentItem PrepareItem(
        Guid requisitionItemId,
        decimal quantity,
        Guid warehouseId,
        Guid storageLocationId)
    {
        EnsureNotClosed();

        if (Status == FulfillmentStatus.OnHold)
            throw new InvalidOperationException(
                "Preparation is not allowed while the fulfillment is on hold.");

        var item = GetItem(requisitionItemId);

        item.PrepareQuantity(quantity, warehouseId, storageLocationId);

        // A new preparation invalidates the previous verification.
        VerifiedAtUtc = null;
        VerifiedByEmployeeId = null;

        if (Status is not (FulfillmentStatus.PartiallyReleased
            or FulfillmentStatus.Released
            or FulfillmentStatus.PartiallyReceived))
        {
            Status = _items.All(x => x.PreparedQuantity >= x.ApprovedQuantity)
                ? FulfillmentStatus.ReadyForRelease
                : _items.Any(x => x.PreparedQuantity > 0)
                    ? FulfillmentStatus.PartiallyPrepared
                    : FulfillmentStatus.Preparing;
        }

        Touch();
        return item;
    }

    public void MarkVerified(Guid employeeId)
    {
        EnsureNotClosed();

        if (Status == FulfillmentStatus.OnHold)
            throw new InvalidOperationException(
                "A fulfillment on hold cannot be verified.");

        if (employeeId == Guid.Empty)
            throw new ArgumentException("Verifying employee is required.", nameof(employeeId));

        if (!_items.Any(x => x.PreparedNotIssuedQuantity > 0))
            throw new InvalidOperationException(
                "There is no prepared quantity waiting for verification.");

        VerifiedByEmployeeId = employeeId;
        VerifiedAtUtc = DateTime.UtcNow;
        Touch();
    }

    public void EnsureCanIssue()
    {
        EnsureNotClosed();

        if (Status == FulfillmentStatus.OnHold)
            throw new InvalidOperationException(
                "A fulfillment on hold cannot release inventory.");

        if (!VerifiedAtUtc.HasValue)
            throw new InvalidOperationException(
                "The prepared items must be verified before inventory is issued.");

        if (!_items.Any(x => x.PreparedNotIssuedQuantity > 0))
            throw new InvalidOperationException(
                "There is no verified quantity waiting to be issued.");
    }

    public void RecordIssued(
        IReadOnlyDictionary<Guid, decimal> issuedQuantities)
    {
        ArgumentNullException.ThrowIfNull(issuedQuantities);

        if (issuedQuantities.Count == 0)
            throw new InvalidOperationException(
                "An issuance must contain at least one quantity.");

        var previousStatus = Status;

        foreach (var (requisitionItemId, quantity) in issuedQuantities)
            GetItem(requisitionItemId).RecordIssuedQuantity(quantity);

        if (_items.All(x => x.IssuedQuantity >= x.ApprovedQuantity))
        {
            Status = FulfillmentStatus.Released;
        }
        else if (_items.Any(x => x.IssuedQuantity > 0))
        {
            Status = FulfillmentStatus.PartiallyReleased;
        }

        // Any new prepared quantity needs a new verification.
        if (issuedQuantities.Count > 0)
        {
            VerifiedAtUtc = null;
            VerifiedByEmployeeId = null;
        }

        if (previousStatus != Status)
            Touch();
        else
            Touch();
    }

    public void RecordReceived(
        IReadOnlyDictionary<Guid, decimal> receivedQuantities,
        Guid receivingEmployeeId)
    {
        ArgumentNullException.ThrowIfNull(receivedQuantities);

        if (receivedQuantities.Count == 0)
            throw new InvalidOperationException(
                "A receiving confirmation must contain at least one quantity.");

        if (receivingEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "Receiving employee is required.",
                nameof(receivingEmployeeId));

        EnsureNotClosed();

        foreach (var (requisitionItemId, quantity) in receivedQuantities)
            GetItem(requisitionItemId).RecordReceivedQuantity(quantity);

        ReceivedByEmployeeId = receivingEmployeeId;
        LastReceivedAtUtc = DateTime.UtcNow;

        if (_items.All(x => x.ReceivedQuantity >= x.ApprovedQuantity))
        {
            Status = FulfillmentStatus.Completed;
            CompletedAtUtc = DateTime.UtcNow;
        }
        else if (_items.Any(x => x.ReceivedQuantity > 0))
        {
            Status = FulfillmentStatus.PartiallyReceived;
        }

        Touch();
    }

    public void PlaceOnHold(string reason)
    {
        EnsureNotClosed();

        if (Status == FulfillmentStatus.OnHold)
            throw new InvalidOperationException("The fulfillment is already on hold.");

        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A hold reason is required.", nameof(reason));

        if (reason.Trim().Length > 500)
            throw new ArgumentException("Hold reason cannot exceed 500 characters.", nameof(reason));

        _statusBeforeHold = Status;
        Status = FulfillmentStatus.OnHold;
        HoldReason = reason.Trim();
        Touch();
    }

    public void Resume()
    {
        if (Status != FulfillmentStatus.OnHold)
            throw new InvalidOperationException("The fulfillment is not on hold.");

        Status = _statusBeforeHold ?? FulfillmentStatus.Preparing;
        _statusBeforeHold = null;
        HoldReason = null;
        Touch();
    }

    public void Cancel()
    {
        if (Status == FulfillmentStatus.Completed)
            throw new InvalidOperationException("A completed fulfillment cannot be cancelled.");

        if (Status == FulfillmentStatus.Cancelled)
            throw new InvalidOperationException("The fulfillment is already cancelled.");

        if (_items.Any(x => x.IssuedQuantity > 0))
            throw new InvalidOperationException(
                "A fulfillment with issued inventory cannot be cancelled.");

        Status = FulfillmentStatus.Cancelled;
        _statusBeforeHold = null;
        Touch();
    }

    private void EnsureNotClosed()
    {
        if (Status == FulfillmentStatus.Completed)
            throw new InvalidOperationException("The fulfillment is already completed.");

        if (Status == FulfillmentStatus.Cancelled)
            throw new InvalidOperationException("The fulfillment is cancelled.");
    }

    private void Touch()
    {
        UpdatedAtUtc = DateTime.UtcNow;
    }
}
