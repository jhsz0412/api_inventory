using Planning.Domain.Enums;

namespace Planning.Domain.Entities;

public sealed class PpmpApprovalHistory
{
    public Guid Id { get; private set; }

    public Guid PpmpId { get; private set; }

    public PpmpApprovalAction Action { get; private set; }

    public Guid? ActorEmployeeId { get; private set; }

    public string? PreviousStatus { get; private set; }

    public string? NewStatus { get; private set; }

    public string? Comments { get; private set; }

    public DateTime OccurredAtUtc { get; private set; }

    private PpmpApprovalHistory()
    {
    }

    public PpmpApprovalHistory(
        Guid ppmpId,
        PpmpApprovalAction action,
        Guid? actorEmployeeId = null,
        string? previousStatus = null,
        string? newStatus = null,
        string? comments = null)
    {
        if (ppmpId == Guid.Empty)
            throw new ArgumentException(
                "PPMP is required.", nameof(ppmpId));

        if (actorEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "Actor employee ID cannot be empty.",
                nameof(actorEmployeeId));

        Id = Guid.NewGuid();
        PpmpId = ppmpId;
        Action = action;
        ActorEmployeeId = actorEmployeeId;
        PreviousStatus = Normalize(previousStatus, 50);
        NewStatus = Normalize(newStatus, 50);
        Comments = Normalize(comments, 2000);
        OccurredAtUtc = DateTime.UtcNow;
    }

    private static string? Normalize(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = value.Trim();

        if (normalized.Length > maxLength)
            throw new ArgumentException(
                $"Value cannot exceed {maxLength} characters.");

        return normalized;
    }
}
