using Fulfillment.Domain.Enums;

namespace Fulfillment.Domain.Entities;

/// <summary>
/// One auditable fulfillment event. Events are append-only and preserve who
/// did what, when, for which item, and the quantity change.
/// </summary>
public sealed class FulfillmentEvent
{
    public Guid Id { get; private set; }

    public Guid FulfillmentRecordId { get; private set; }

    public Guid RequisitionId { get; private set; }

    public FulfillmentEventType EventType { get; private set; }

    public Guid EmployeeId { get; private set; }

    public Guid? DepartmentId { get; private set; }

    public Guid? RequisitionItemId { get; private set; }

    public Guid? InventoryItemId { get; private set; }

    public decimal? PreviousQuantity { get; private set; }

    public decimal? NewQuantity { get; private set; }

    public string? ReferenceNumber { get; private set; }

    public string? Remarks { get; private set; }

    public DateTime OccurredAtUtc { get; private set; }

    private FulfillmentEvent()
    {
    }

    public FulfillmentEvent(
        Guid fulfillmentRecordId,
        Guid requisitionId,
        FulfillmentEventType eventType,
        Guid employeeId,
        Guid? departmentId = null,
        Guid? requisitionItemId = null,
        Guid? inventoryItemId = null,
        decimal? previousQuantity = null,
        decimal? newQuantity = null,
        string? referenceNumber = null,
        string? remarks = null)
    {
        if (fulfillmentRecordId == Guid.Empty)
            throw new ArgumentException(
                "Fulfillment record is required.",
                nameof(fulfillmentRecordId));

        if (requisitionId == Guid.Empty)
            throw new ArgumentException(
                "Requisition is required.",
                nameof(requisitionId));

        if (employeeId == Guid.Empty)
            throw new ArgumentException(
                "Employee is required.",
                nameof(employeeId));

        if (remarks?.Trim().Length > 500)
            throw new ArgumentException(
                "Remarks cannot exceed 500 characters.",
                nameof(remarks));

        Id = Guid.NewGuid();
        FulfillmentRecordId = fulfillmentRecordId;
        RequisitionId = requisitionId;
        EventType = eventType;
        EmployeeId = employeeId;
        DepartmentId = departmentId;
        RequisitionItemId = requisitionItemId;
        InventoryItemId = inventoryItemId;
        PreviousQuantity = previousQuantity;
        NewQuantity = newQuantity;
        ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber)
            ? null
            : referenceNumber.Trim();
        Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        OccurredAtUtc = DateTime.UtcNow;
    }
}
