namespace Planning.Application.DTOs.Ppmps;

public sealed record CreatePpmpRequest(
    Guid FiscalYearId,
    Guid DepartmentId,
    string Code,
    string? Description);

public sealed record UpdatePpmpRequest(
    string Code,
    string? Description);

public sealed record PpmpApprovalActionRequest(
    string? Comments);

public sealed record PpmpFilterRequest(
    Guid? FiscalYearId = null,
    Guid? DepartmentId = null,
    string? Status = null);
