using Approvals.Domain.Enums;
using Approvals.Infrastructure.Persistence;
using Fulfillment.Application.Interfaces;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

public sealed class RequisitionSlipQuery(IRequisitionService requisitions, ApprovalsDbContext approvals,
    InventoryDbContext inventory, OrganizationDbContext organization, IReceivingRepository receiving,
    RequisitionsDbContext documents)
    : IRequisitionSlipQuery
{
    public async Task<RequisitionSlip?> GetAsync(Guid requisitionId, CancellationToken cancellationToken)
    {
        var request = await requisitions.GetByIdAsync(requisitionId, cancellationToken);
        if (request is null) return null;

        var steps = await approvals.RequisitionApprovals.AsNoTracking()
            .Where(a => a.RequisitionId == requisitionId && !a.IsCancelled)
            .SelectMany(a => a.Steps).Where(s => s.Status == ApprovalStepStatus.Approved)
            .OrderBy(s => s.SequenceOrder).Take(2)
            .Select(s => new { s.ApproverEmployeeId, s.ActedAtUtc }).ToListAsync(cancellationToken);

        var ledger = await receiving.GetAsync([requisitionId], cancellationToken);
        var receipts = ledger.Receipts.Where(r => r.RequisitionId == requisitionId &&
                r.Lines.Any(line => line.QuantityReceived > 0))
            .OrderBy(r => r.ReceivedAtUtc).ThenBy(r => r.Id).ToList();
        var employeeIds = steps.Select(s => s.ApproverEmployeeId)
            .Concat(receipts.Select(r => r.ReceivedByEmployeeId)).Append(request.RequestedByEmployeeId)
            .Distinct().ToArray();
        var employees = await (from e in organization.Employees.AsNoTracking()
            where employeeIds.Contains(e.Id)
            join p in organization.Positions on e.PositionId equals p.Id into positions
            from position in positions.DefaultIfEmpty()
            select new { e.Id, e.FirstName, e.MiddleName, e.LastName,
                Designation = position == null ? null : position.Name, e.SignatureImageContentType,
                e.SignatureImageData }).ToDictionaryAsync(e => e.Id, cancellationToken);

        SlipSigner? Signer(Guid? id, DateTime? date, string? recordedName = null)
        {
            if (id is null) return null;
            employees.TryGetValue(id.Value, out var employee);
            var name = recordedName ?? string.Join(" ", new[] { employee?.FirstName,
                employee?.MiddleName, employee?.LastName }.Where(n => !string.IsNullOrWhiteSpace(n)));
            var signature = employee?.SignatureImageData is { Length: > 0 } bytes &&
                employee.SignatureImageContentType is "image/png" or "image/jpeg" or "image/webp"
                ? $"data:{employee.SignatureImageContentType};base64,{Convert.ToBase64String(bytes)}" : null;
            return new(name, employee?.Designation, date, signature);
        }

        var itemIds = request.Items.Select(i => i.InventoryItemId).Distinct().ToArray();
        var catalog = await (from item in inventory.InventoryItems.AsNoTracking()
            where itemIds.Contains(item.Id)
            join stock in inventory.InventoryStockBalances on item.Id equals stock.InventoryItemId into balances
            from balance in balances.DefaultIfEmpty()
            select new { item.Id, item.Description, OnHand = balance == null ? 0m : balance.QuantityOnHand })
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        var issuances = await documents.RequisitionIssuances.AsNoTracking()
            .Where(document => document.RequisitionId == requisitionId)
            .Select(document => new { document.Status, Lines = document.Items
                .Select(line => new { line.RequisitionItemId, line.QuantityIssued }).ToList() })
            .ToListAsync(cancellationToken);
        var issuedByLine = issuances.Where(document => document.Status == RequisitionIssuanceStatus.Issued)
            .SelectMany(document => document.Lines).GroupBy(line => line.RequisitionItemId)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.QuantityIssued));

        var lines = request.Items.Select(i =>
        {
            catalog.TryGetValue(i.InventoryItemId, out var item);
            var issued = issuances.Count == 0 ? i.FulfilledQuantity : issuedByLine.GetValueOrDefault(i.Id);
            var balance = Math.Max(0, i.QuantityRequested - issued);
            bool? available = balance == 0 ? true : item == null ? null : item.OnHand >= balance;
            var description = string.Join(" — ", new[] { i.ItemName, item?.Description }
                .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct());
            return new SlipLine(i.StockNumber, i.UnitOfMeasureCode ?? i.UnitOfMeasure,
                description, i.QuantityRequested, available, issued, balance, i.Notes);
        }).ToList();

        var first = steps.ElementAtOrDefault(0);
        var second = steps.ElementAtOrDefault(1);
        return new(request.RequisitionNumber, request.Department?.Name, request.Purpose, lines,
            Signer(request.RequestedByEmployeeId, request.RequestedAtUtc, request.RequestedBy?.FullName),
            Signer(first?.ApproverEmployeeId, first?.ActedAtUtc),
            Signer(second?.ApproverEmployeeId, second?.ActedAtUtc),
            receipts.Select(r => Signer(r.ReceivedByEmployeeId, r.ReceivedAtUtc, r.ReceiverName)!).ToList());
    }
}
