namespace Requisitions.Application.DTOs;

/// <summary>
/// Aggregated PPMP item usage from requisitions. Reserved quantities and
/// budgets are outstanding commitments; fulfilled values are quantities
/// already issued.
/// </summary>
public sealed record RequisitionPpmpUsage(
    Guid PPMPItemId,
    decimal ReservedQuantity,
    decimal FulfilledQuantity,
    decimal ReservedBudget,
    decimal FulfilledBudget);
