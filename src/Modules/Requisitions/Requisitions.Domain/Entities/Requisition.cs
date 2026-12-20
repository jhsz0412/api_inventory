namespace Requisitions.Domain.Entities;

using Requisitions.Domain.Enums;
using System.Text.RegularExpressions;

public sealed class Requisition
{
    private static readonly Regex RisNumberPattern = new(
        @"^CS-[0-9]{2}-[0-9]{2}-[0-9]{3}$",
        RegexOptions.CultureInvariant);

    public Guid Id { get; private set; }

    /// <summary>
    /// The official RIS document number. New requisitions use the
    /// CS-YY-MM-### format; historical REQ-... values remain valid.
    /// </summary>
    public string RequisitionNumber { get; private set; } = string.Empty;

    public Guid RequestedByEmployeeId { get; private set; }

    /// <summary>
    /// The employee designated to receive the issued items on behalf of the
    /// requesting department. Optional until the document is prepared.
    /// </summary>
    public Guid? ReceivedByEmployeeId { get; private set; }

    public Guid DepartmentId { get; private set; }

    public Guid FiscalYearId { get; private set; }

    public DateTime RequestedAtUtc { get; private set; }

    public string Purpose { get; private set; } = string.Empty;

    public RequisitionStatus Status { get; private set; } = RequisitionStatus.Draft;

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<RequisitionItem> Items => _items.AsReadOnly();

    private readonly List<RequisitionItem> _items = [];

    private Requisition()
    {
    }

    public Requisition(
        Guid requestedByEmployeeId,
        Guid departmentId,
        Guid fiscalYearId,
        string purpose,
        Guid? receivedByEmployeeId = null)
    {
        if (requestedByEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "Requesting employee is required.",
                nameof(requestedByEmployeeId));

        if (departmentId == Guid.Empty)
            throw new ArgumentException(
                "Department is required.",
                nameof(departmentId));

        if (fiscalYearId == Guid.Empty)
            throw new ArgumentException(
                "Fiscal year is required.",
                nameof(fiscalYearId));

        if (string.IsNullOrWhiteSpace(purpose))
            throw new ArgumentException(
                "Requisition purpose is required.",
                nameof(purpose));

        if (purpose.Trim().Length > 500)
            throw new ArgumentException(
                "Purpose cannot exceed 500 characters.",
                nameof(purpose));

        if (receivedByEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "The designated receiving employee cannot be an empty identifier.",
                nameof(receivedByEmployeeId));

        Id = Guid.NewGuid();
        RequestedByEmployeeId = requestedByEmployeeId;
        DepartmentId = departmentId;
        FiscalYearId = fiscalYearId;
        Purpose = purpose.Trim();
        ReceivedByEmployeeId = receivedByEmployeeId;
        RequestedAtUtc = DateTime.UtcNow;
    }


    public void AssignRequisitionNumber(string number)
        {
            if (string.IsNullOrWhiteSpace(number))
                throw new ArgumentException(
                    "Requisition number is required.",
                    nameof(number));

            if (number.Trim().Length > 30)
                throw new ArgumentException(
                    "Requisition number cannot exceed 30 characters.",
                    nameof(number));

            if (!string.IsNullOrEmpty(RequisitionNumber))
                throw new InvalidOperationException(
                    "A requisition number has already been assigned.");

            var normalized = number.Trim();

            if (!RisNumberPattern.IsMatch(normalized))
                throw new ArgumentException(
                    "New requisition numbers must use the official RIS " +
                    "format CS-YY-MM-###.",
                    nameof(number));

            RequisitionNumber = normalized;
        }

    /// <summary>
    /// Changes the employee designated to receive the issued items. The
    /// designated employee must belong to the requesting department and be
    /// active; that organization validation is performed by the application
    /// layer because Organization is a separate module.
    /// </summary>
    public void ChangeReceivedBy(Guid? receivedByEmployeeId)
    {
        if (Status is not (RequisitionStatus.Draft or RequisitionStatus.Returned or RequisitionStatus.Submitted))
            throw new InvalidOperationException(
                "The designated receiving employee can only be changed while " +
                "the requisition is draft or submitted.");

        if (receivedByEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "The designated receiving employee cannot be an empty identifier.",
                nameof(receivedByEmployeeId));

        ReceivedByEmployeeId = receivedByEmployeeId;
    }

    public void AddItem(RequisitionItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.RequisitionId != Id)
            throw new ArgumentException(
                "The item belongs to a different requisition.",
                nameof(item));

        if (_items.Any(existing =>
                existing.InventoryItemId == item.InventoryItemId))
            throw new InvalidOperationException(
                "This inventory item is already included in the requisition.");

        if (_items.Any(existing =>
                existing.PPMPItemId == item.PPMPItemId))
            throw new InvalidOperationException(
                "This PPMP item is already included in the requisition.");

        _items.Add(item);
    }

    public void RemoveItem(Guid requisitionItemId)
    {
        var item = _items.FirstOrDefault(
            existing => existing.Id == requisitionItemId);

        if (item is null)
            throw new InvalidOperationException(
                "The requisition item was not found.");

        _items.Remove(item);
    }

    public void Submit()
    {
        if (Status is not (RequisitionStatus.Draft or RequisitionStatus.Returned))
            throw new InvalidOperationException(
                "Only draft or returned requisitions can be submitted.");

        if (_items.Count == 0)
            throw new InvalidOperationException(
                "A requisition must contain at least one item.");

        Status = RequisitionStatus.Submitted;
    }

    public void Approve()
    {
        if (Status != RequisitionStatus.Submitted)
            throw new InvalidOperationException(
                "Only submitted requisitions can be approved.");

        Status = RequisitionStatus.Approved;
    }

    public void Reject()
    {
        if (Status != RequisitionStatus.Submitted)
            throw new InvalidOperationException(
                "Only submitted requisitions can be rejected.");

        Status = RequisitionStatus.Rejected;
    }

    public void ReturnForRevision()
    {
        if (Status != RequisitionStatus.Submitted)
            throw new InvalidOperationException("Only submitted requisitions can be returned.");

        Status = RequisitionStatus.Returned;
    }

    public void Cancel()
    {
        if (Status is not (RequisitionStatus.Draft or RequisitionStatus.Returned or RequisitionStatus.Submitted))
            throw new InvalidOperationException(
                "Only draft, returned or submitted requisitions can be cancelled.");

        Status = RequisitionStatus.Cancelled;
    }


    public void BeginFulfillment()
    {
        if (Status != RequisitionStatus.Approved)
            throw new InvalidOperationException(
                "Only approved requisitions can begin fulfillment.");

        Status = RequisitionStatus.FulfillmentInProgress;
    }

    public void MarkFulfilled()
    {
        if (Status != RequisitionStatus.FulfillmentInProgress)
            throw new InvalidOperationException(
                "Only requisitions in progress can be marked fulfilled.");

        foreach (var item in _items)
            item.MarkFulfilled();

        Status = RequisitionStatus.Fulfilled;
    }

    /// <summary>
    /// Applies one warehouse issuance document to the requisition. Quantities
    /// accumulate per requisition item; the requisition becomes fulfilled only
    /// when every item has zero remaining quantity.
    /// </summary>
    public void ApplyIssuance(
        IReadOnlyDictionary<Guid, decimal> issuedQuantities)
    {
        ArgumentNullException.ThrowIfNull(issuedQuantities);

        if (issuedQuantities.Count == 0)
            throw new InvalidOperationException(
                "An issuance must contain at least one quantity.");

        if (Status == RequisitionStatus.Approved)
            BeginFulfillment();

        if (Status != RequisitionStatus.FulfillmentInProgress)
            throw new InvalidOperationException(
                "Only approved requisitions or requisitions in progress can " +
                "record a warehouse issuance.");

        foreach (var (requisitionItemId, quantityIssued) in issuedQuantities)
        {
            var item = _items.FirstOrDefault(
                existing => existing.Id == requisitionItemId)
                ?? throw new InvalidOperationException(
                    $"Requisition item '{requisitionItemId}' does not belong " +
                    $"to requisition '{RequisitionNumber}'.");

            item.RecordIssuedQuantity(quantityIssued);
        }

        if (_items.All(item => item.IsFullyFulfilled))
            Status = RequisitionStatus.Fulfilled;
    }

    public void RestoreApprovedStatus()
    {
        if (Status != RequisitionStatus.FulfillmentInProgress)
            throw new InvalidOperationException(
                "Only requisitions in progress can be restored to approved.");

        Status = RequisitionStatus.Approved;
    }

}