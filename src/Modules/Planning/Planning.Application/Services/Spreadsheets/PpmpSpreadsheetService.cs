using System.Text;
using BuildingBlocks.Application.Security;
using Planning.Application.Contracts;
using Planning.Application.DTOs.Ppmps;
using Planning.Domain.Enums;

namespace Planning.Application.Services.Spreadsheets;

public sealed partial class PpmpSpreadsheetService(
    IPpmpService ppmps,
    IFiscalYearService fiscalYears,
    IPlanningDepartmentLookup departments,
    IPlanningInventoryCodeLookup inventory,
    IAccessContextProvider accessContext,
    IPlanningWorkbook workbook,
    IPlanningWorkbookTransaction transaction)
{
    private const string FiscalYearCode = "Fiscal Year Code";
    private const string DepartmentCode = "Department Code";
    private const string PpmpCode = "PPMP Code";
    private const string ItemCode = "Inventory Item Code";
    private const string Quantity = "Planned Quantity";
    private const string Cost = "Estimated Unit Cost";
    private const string Status = "Status";
    private const string Description = "Description";
    private const string ApprovedQuantity = "Approved Quantity";
    private const string ApprovedCost = "Approved Unit Cost";

    private static readonly PlanningWorkbookSheet Plans = new(
        "PPMPs", [FiscalYearCode, DepartmentCode, PpmpCode, Description],
        [Status, "Estimated Budget", "Approval History"]);

    private static readonly PlanningWorkbookSheet Items = new(
        "PPMP Items", [FiscalYearCode, DepartmentCode, PpmpCode, ItemCode, Quantity, Cost],
        ["Item Name", "Unit Code", "Estimated Total Cost", ApprovedQuantity, ApprovedCost, "Approved Total Cost"]);

    public PlanningWorkbookDownload CreateTemplate() =>
        new(workbook.Write((Plans, []), (Items, [])), "ppmps-import-template.xlsx");

    public async Task<PlanningWorkbookDownload> ExportAsync(
        PpmpFilterRequest filter, CancellationToken cancellationToken)
    {
        var status = NormalizeStatusFilter(filter.Status);
        var plans = await ppmps.GetAllAsync(filter with { Status = status?.ToString() }, cancellationToken);
        return await WriteExportAsync(plans, StatusSlug(status), cancellationToken);
    }

    public async Task<PlanningWorkbookDownload?> ExportOneAsync(Guid id, CancellationToken cancellationToken)
    {
        var plan = await ppmps.GetByIdAsync(id, cancellationToken);
        return plan is null
            ? null
            : await WriteExportAsync([plan], StatusSlug(NormalizeStatusFilter(plan.Status)), cancellationToken);
    }

    private async Task<PlanningWorkbookDownload> WriteExportAsync(
        IReadOnlyList<PpmpResponse> plans, string fileFilter, CancellationToken token)
    {
        var planRows = new List<object?[]>(plans.Count);
        var lineRows = new List<object?[]>();
        if (plans.Count > 0)
        {
            var years = (await fiscalYears.GetAllAsync(token)).ToDictionary(year => year.Id);
            var departmentCodes = new Dictionary<Guid, string>();
            foreach (var id in plans.Select(plan => plan.DepartmentId).Distinct())
                departmentCodes.Add(id, (await departments.GetByIdAsync(id, token))?.Code ?? string.Empty);

            foreach (var plan in plans)
            {
                var yearCode = years.GetValueOrDefault(plan.FiscalYearId)?.Code;
                var departmentCode = departmentCodes[plan.DepartmentId];
                planRows.Add([yearCode, departmentCode, plan.Code, plan.Description, plan.Status,
                    plan.TotalEstimatedBudget, FormatApprovalHistory(plan.ApprovalHistory)]);
                foreach (var item in plan.Items)
                {
                    lineRows.Add([yearCode, departmentCode, plan.Code, item.ItemCode, item.PlannedQuantity,
                        item.EstimatedUnitCost, item.ItemName, item.UnitOfMeasureCode, item.EstimatedTotalCost,
                        item.ApprovedQuantity, item.ApprovedUnitCost, item.ApprovedTotalCost]);
                }
            }
        }

        return new(workbook.Write((Plans, planRows), (Items, lineRows)),
            PlanningSheetRow.ExportFileName("ppmps", fileFilter));
    }

    private static string FormatApprovalHistory(IReadOnlyCollection<PpmpApprovalHistoryResponse> history)
    {
        const int maxCellLength = 32_767;
        const string omitted = "Earlier entries are available in PPMP Details.";
        var result = new StringBuilder();
        foreach (var entry in history.OrderByDescending(entry => entry.OccurredAtUtc))
        {
            var line = FormattableString.Invariant($"{entry.OccurredAtUtc:u} | {entry.Action}");
            if (!string.IsNullOrWhiteSpace(entry.ActorEmployeeName))
                line += $" | {entry.ActorEmployeeName}";
            if (!string.IsNullOrWhiteSpace(entry.Comments))
                line += $" | {entry.Comments}";

            if (result.Length + line.Length + omitted.Length + 2 > maxCellLength)
            {
                result.Append(omitted);
                break;
            }

            result.Append(line).Append('\n');
        }

        return result.ToString().TrimEnd();
    }

    private static PpmpStatus? NormalizeStatusFilter(string? status)
    {
        var text = status?.Trim();
        if (string.IsNullOrEmpty(text) || text.Equals("all", StringComparison.OrdinalIgnoreCase))
            return null;

        return Enum.GetValues<PpmpStatus>().Where(value =>
                value.ToString().Equals(text, StringComparison.OrdinalIgnoreCase))
            .Select(value => (PpmpStatus?)value)
            .FirstOrDefault()
            ?? throw new ArgumentException($"'{status}' is not a valid PPMP status.");
    }

    private static string StatusSlug(PpmpStatus? status) => status switch
    {
        null => "all",
        PpmpStatus.ReturnedForRevision => "returned-for-revision",
        _ => status.Value.ToString().ToLowerInvariant()
    };
}
