namespace Requisitions.Application.DTOs;

public sealed record RequisitionSlip(string RequisitionNumber, string? Office, string Purpose,
    IReadOnlyList<SlipLine> Items, SlipSigner? RequestedBy, SlipSigner? ApprovedBy,
    SlipSigner? IssuedBy, IReadOnlyList<SlipSigner> ReceivedBy);

public sealed record SlipLine(string? StockNumber, string? Unit, string? Description,
    decimal Requested, bool? Available, decimal Issued, decimal Balance, string? Remarks);

public sealed record SlipSigner(string? Name, string? Designation, DateTime? Date,
    string? Signature);
