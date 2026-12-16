namespace Approvals.Domain.Enums;

/// <summary>
/// The business process an approval workflow governs.
///
/// A department may have one active workflow per approval type, so a
/// requisition workflow and a PPMP workflow can be active at the same time
/// without competing for the same activation slot.
/// </summary>
public enum ApprovalType
{
    Requisition = 1,
    Ppmp = 2
}
