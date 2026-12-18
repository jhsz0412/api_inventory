using System.ComponentModel.DataAnnotations;

namespace Requisitions.Application.DTOs;

public sealed class RequisitionListRequest
{
    // Opt in to the paged representation; existing no-query clients keep the array response.
    public bool Paged { get; init; }
    [StringLength(200)]
    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? ApprovalStatus { get; init; }
    public Guid? FiscalYearId { get; init; }
    public Guid? CreatorId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public string SortBy { get; init; } = "requestedAt";
    public bool Descending { get; init; } = true;
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;
    [Range(1, 100)]
    public int PageSize { get; init; } = 25;
}
