using Planning.Domain.Enums;

namespace Planning.Domain.Entities;

public sealed class Ppmp
{
    public Guid Id { get; private set; }

    public Guid FiscalYearId { get; private set; }

    public Guid DepartmentId { get; private set; }

    /// <summary>
    /// The employee who created the PPMP. Recorded so approval can refuse a
    /// self-approval, the same rule requisitions apply to their requester.
    /// </summary>
    public Guid? CreatedByEmployeeId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public PpmpStatus Status { get; private set; } = PpmpStatus.Draft;

    public decimal TotalEstimatedBudget { get; private set; }

    public DateTime? SubmittedAtUtc { get; private set; }

    public DateTime? ApprovedAtUtc { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    private readonly List<PpmpItem> _items = [];

    public IReadOnlyCollection<PpmpItem> Items => _items.AsReadOnly();

    private readonly List<PpmpApprovalHistory> _approvalHistory = [];

    public IReadOnlyCollection<PpmpApprovalHistory> ApprovalHistory =>
        _approvalHistory.AsReadOnly();

    public bool IsApproved => Status == PpmpStatus.Approved;

    public bool IsEditable =>
        Status is PpmpStatus.Draft or PpmpStatus.ReturnedForRevision;

    private Ppmp()
    {
    }

    public Ppmp(
        Guid fiscalYearId,
        Guid departmentId,
        string code,
        string? description = null,
        Guid? createdByEmployeeId = null)
    {
        if (fiscalYearId == Guid.Empty)
            throw new ArgumentException(
                "Fiscal year is required.", nameof(fiscalYearId));

        if (departmentId == Guid.Empty)
            throw new ArgumentException(
                "Department is required.", nameof(departmentId));

        ValidateCode(code);
        ValidateDescription(description);

        Id = Guid.NewGuid();
        FiscalYearId = fiscalYearId;
        DepartmentId = departmentId;
        CreatedByEmployeeId = createdByEmployeeId;
        Code = NormalizeCode(code);
        Description = NormalizeDescription(description);
        Status = PpmpStatus.Draft;
        CreatedAtUtc = DateTime.UtcNow;
        UpdatedAtUtc = CreatedAtUtc;
    }

    public void UpdateDetails(string code, string? description)
    {
        EnsureEditable();

        ValidateCode(code);
        ValidateDescription(description);

        Code = NormalizeCode(code);
        Description = NormalizeDescription(description);
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void AddItem(PpmpItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        EnsureEditable();

        if (item.PpmpId != Id)
            throw new ArgumentException(
                "The PPMP item belongs to a different PPMP.", nameof(item));

        if (_items.Any(existing =>
                existing.InventoryItemId == item.InventoryItemId))
            throw new InvalidOperationException(
                "This inventory item is already included in the PPMP.");

        _items.Add(item);
        RecalculateTotalEstimatedBudget();
    }

    public void ReplaceItemAmounts(
        Guid ppmpItemId,
        decimal plannedQuantity,
        decimal estimatedUnitCost)
    {
        EnsureEditable();

        var item = GetItem(ppmpItemId);
        item.UpdateAmounts(plannedQuantity, estimatedUnitCost);
        RecalculateTotalEstimatedBudget();
    }

    public void RemoveItem(Guid ppmpItemId)
    {
        EnsureEditable();

        var item = GetItem(ppmpItemId);
        _items.Remove(item);
        RecalculateTotalEstimatedBudget();
    }

    public PpmpApprovalHistory Submit(
        Guid? actorEmployeeId = null,
        string? comments = null)
    {
        if (Status is not (PpmpStatus.Draft or PpmpStatus.ReturnedForRevision))
            throw new InvalidOperationException(
                "Only draft or returned PPMPs can be submitted.");

        if (_items.Count == 0)
            throw new InvalidOperationException(
                "A PPMP must contain at least one item before it can be submitted.");

        var previous = Status.ToString();
        Status = PpmpStatus.Submitted;
        SubmittedAtUtc = DateTime.UtcNow;
        ApprovedAtUtc = null;
        UpdatedAtUtc = DateTime.UtcNow;

        return AddHistory(
            PpmpApprovalAction.Submitted,
            previous,
            Status.ToString(),
            actorEmployeeId,
            comments);
    }

    public PpmpApprovalHistory Approve(
        Guid? actorEmployeeId,
        string? comments = null)
    {
        if (Status != PpmpStatus.Submitted)
            throw new InvalidOperationException(
                "Only submitted PPMPs can be approved.");

        if (_items.Count == 0)
            throw new InvalidOperationException(
                "A PPMP must contain at least one item before it can be approved.");

        foreach (var item in _items)
            item.CaptureApprovedBaseline();

        Status = PpmpStatus.Approved;
        ApprovedAtUtc = DateTime.UtcNow;
        UpdatedAtUtc = DateTime.UtcNow;

        return AddHistory(
            PpmpApprovalAction.Approved,
            PpmpStatus.Submitted.ToString(),
            Status.ToString(),
            actorEmployeeId,
            comments);
    }

    public PpmpApprovalHistory ReturnForRevision(
        Guid? actorEmployeeId,
        string? comments = null)
    {
        if (Status is not (PpmpStatus.Submitted or PpmpStatus.Approved))
            throw new InvalidOperationException(
                "Only submitted or approved PPMPs can be returned for revision.");

        var previous = Status.ToString();
        Status = PpmpStatus.ReturnedForRevision;
        SubmittedAtUtc = null;
        ApprovedAtUtc = null;
        UpdatedAtUtc = DateTime.UtcNow;

        return AddHistory(
            PpmpApprovalAction.ReturnedForRevision,
            previous,
            Status.ToString(),
            actorEmployeeId,
            comments);
    }

    public PpmpApprovalHistory Reject(
        Guid? actorEmployeeId,
        string? comments = null)
    {
        if (Status != PpmpStatus.Submitted)
            throw new InvalidOperationException(
                "Only submitted PPMPs can be rejected.");

        var previous = Status.ToString();
        Status = PpmpStatus.Rejected;
        SubmittedAtUtc = null;
        ApprovedAtUtc = null;
        UpdatedAtUtc = DateTime.UtcNow;

        return AddHistory(
            PpmpApprovalAction.Rejected,
            previous,
            Status.ToString(),
            actorEmployeeId,
            comments);
    }

    public PpmpApprovalHistory AddHistory(
        PpmpApprovalAction action,
        string? previousStatus,
        string? newStatus,
        Guid? actorEmployeeId = null,
        string? comments = null)
    {
        var history = new PpmpApprovalHistory(
            Id,
            action,
            actorEmployeeId,
            previousStatus,
            newStatus,
            comments);

        _approvalHistory.Add(history);
        return history;
    }

    public PpmpItem GetItem(Guid ppmpItemId)
    {
        return _items.FirstOrDefault(item => item.Id == ppmpItemId)
            ?? throw new KeyNotFoundException(
                "The PPMP item was not found.");
    }

    private void RecalculateTotalEstimatedBudget()
    {
        TotalEstimatedBudget = decimal.Round(
            _items.Sum(item => item.EstimatedTotalCost),
            4,
            MidpointRounding.AwayFromZero);
        UpdatedAtUtc = DateTime.UtcNow;
    }

    private void EnsureEditable()
    {
        if (!IsEditable)
            throw new InvalidOperationException(
                "Only draft or returned-for-revision PPMPs can be edited. " +
                "An approved PPMP must be returned for revision before it can change.");
    }

    private static string NormalizeCode(string code) =>
        code.Trim().ToUpperInvariant();

    private static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private static void ValidateCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException(
                "PPMP reference number is required.", nameof(code));

        if (code.Trim().Length > 50)
            throw new ArgumentException(
                "PPMP reference number cannot exceed 50 characters.",
                nameof(code));
    }

    private static void ValidateDescription(string? description)
    {
        if (description?.Trim().Length > 1000)
            throw new ArgumentException(
                "PPMP description cannot exceed 1000 characters.",
                nameof(description));
    }
}
