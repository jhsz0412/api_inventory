namespace Requisitions.Application.DTOs;

/// <summary>
/// Sets or clears the employee designated to receive the RIS items. A null
/// value clears the designation.
/// </summary>
public sealed record UpdateRequisitionReceivedByRequest(
    Guid? ReceivedByEmployeeId);
