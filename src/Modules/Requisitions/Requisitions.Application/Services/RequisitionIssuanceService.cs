using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace Requisitions.Application.Services;

/// <summary>
/// Coordinates the warehouse issuance document with the Inventory module.
/// Phase 4 supports one complete issuance of the remaining approved
/// quantities; partial and repeated issuance are later phases.
/// </summary>
public sealed class RequisitionIssuanceService : IRequisitionIssuanceService
{
    private readonly IRequisitionRepository _requisitionRepository;
    private readonly IRequisitionIssuanceRepository _issuanceRepository;
    private readonly IRequisitionIssuanceInventoryService _inventoryService;
    private readonly IRequisitionIssuanceUnitOfWork _unitOfWork;
    private readonly IRequisitionOrganizationDirectory _organizationDirectory;
    private readonly IRequisitionApprovalSummaryProvider _approvalSummaryProvider;

    public RequisitionIssuanceService(
        IRequisitionRepository requisitionRepository,
        IRequisitionIssuanceRepository issuanceRepository,
        IRequisitionIssuanceInventoryService inventoryService,
        IRequisitionIssuanceUnitOfWork unitOfWork,
        IRequisitionOrganizationDirectory organizationDirectory,
        IRequisitionApprovalSummaryProvider approvalSummaryProvider)
    {
        _requisitionRepository = requisitionRepository;
        _issuanceRepository = issuanceRepository;
        _inventoryService = inventoryService;
        _unitOfWork = unitOfWork;
        _organizationDirectory = organizationDirectory;
        _approvalSummaryProvider = approvalSummaryProvider;
    }

    public async Task<RequisitionIssuanceDetailResponse> CreateAsync(
        Guid requisitionId,
        CreateRequisitionIssuanceRequest request,
        Guid issuedByEmployeeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (requisitionId == Guid.Empty)
            throw new ArgumentException(
                "Requisition ID is required.",
                nameof(requisitionId));

        if (issuedByEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "The issuing employee is required.",
                nameof(issuedByEmployeeId));

        ValidateRequestShape(request);

        // Replaying the same request must return the already-issued document
        // without deducting stock again.
        var existing = await FindIssuedDocumentAsync(
            requisitionId,
            cancellationToken);

        if (existing is not null)
            return await MapDetailAsync(existing, cancellationToken);

        var now = DateTime.UtcNow;

        // The sequence is reserved outside the issuance transaction. A gap is
        // acceptable; reusing an issuance number is not.
        var sequence = await _issuanceRepository.GetNextMonthlySequenceAsync(
            now.Year,
            now.Month,
            cancellationToken);

        var issuanceNumber = RequisitionIssuanceNumberSequence.FormatNumber(
            now.Year,
            now.Month,
            sequence);

        var issuance = await _unitOfWork.ExecuteAsync(
            token => CreateIssuanceAsync(
                requisitionId,
                request,
                issuedByEmployeeId,
                issuanceNumber,
                token),
            cancellationToken);

        return await MapDetailAsync(issuance, cancellationToken);
    }

    public async Task<IReadOnlyCollection<RequisitionIssuanceResponse>>
        GetByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
    {
        if (requisitionId == Guid.Empty)
            throw new ArgumentException(
                "Requisition ID is required.",
                nameof(requisitionId));

        var issuances = await _issuanceRepository.GetByRequisitionIdAsync(
            requisitionId,
            cancellationToken);

        return issuances.Select(MapResponse).ToArray();
    }

    public async Task<RequisitionIssuanceDetailResponse?> GetByIdAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default)
    {
        if (issuanceId == Guid.Empty)
            throw new ArgumentException(
                "Issuance ID is required.",
                nameof(issuanceId));

        var issuance = await _issuanceRepository.GetByIdAsync(
            issuanceId,
            cancellationToken);

        return issuance is null
            ? null
            : await MapDetailAsync(issuance, cancellationToken);
    }

    public Task<bool> HasIssuedDocumentAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        if (requisitionId == Guid.Empty)
            throw new ArgumentException(
                "Requisition ID is required.",
                nameof(requisitionId));

        return _issuanceRepository.HasIssuedDocumentAsync(
            requisitionId,
            cancellationToken);
    }

    private async Task<RequisitionIssuance> CreateIssuanceAsync(
        Guid requisitionId,
        CreateRequisitionIssuanceRequest request,
        Guid issuedByEmployeeId,
        string issuanceNumber,
        CancellationToken cancellationToken)
    {
        var requisition = await _requisitionRepository.GetByIdAsync(
            requisitionId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Requisition '{requisitionId}' was not found.");

        // The replay check is repeated inside the transaction so a concurrent
        // request cannot create a second issued document.
        var existing = await FindIssuedDocumentAsync(
            requisitionId,
            cancellationToken);

        if (existing is not null)
            return existing;

        ValidateRequisition(requisition);

        var lines = BuildLines(requisition, request);

        var stockContext = new RequisitionIssuanceStockContext(
            requisition.Id,
            issuanceNumber,
            requisition.RequisitionNumber,
            $"Warehouse issuance {issuanceNumber} for RIS " +
            $"{requisition.RequisitionNumber}",
            lines
                .Select(line => new RequisitionIssuanceStockItem(
                    line.InventoryItemId,
                    line.StorageLocationId,
                    line.QuantityIssued))
                .ToArray());

        // Validate everything before any tracked document or stock change is
        // created.
        await _inventoryService.ValidateAsync(
            stockContext,
            cancellationToken);

        var issuance = new RequisitionIssuance(
            issuanceNumber,
            requisition.Id,
            issuedByEmployeeId,
            request.Remarks);

        foreach (var line in lines)
        {
            issuance.AddItem(new RequisitionIssuanceItem(
                issuance.Id,
                line.RequisitionItemId,
                line.InventoryItemId,
                line.StorageLocationId,
                line.QuantityIssued));
        }

        await _issuanceRepository.AddAsync(issuance, cancellationToken);

        // The Inventory module persists its balance changes and StockOut
        // transactions through the shared SQL transaction.
        await _inventoryService.IssueAsync(
            stockContext,
            cancellationToken);

        issuance.MarkIssued();

        if (requisition.Status == RequisitionStatus.Approved)
            requisition.BeginFulfillment();

        requisition.MarkFulfilled();

        // Persists the issuance document, its items, and the requisition
        // status in the same transaction as the stock deduction.
        await _requisitionRepository.SaveChangesAsync(cancellationToken);

        return issuance;
    }

    private async Task<RequisitionIssuance?> FindIssuedDocumentAsync(
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        var issuances = await _issuanceRepository.GetByRequisitionIdAsync(
            requisitionId,
            cancellationToken);

        return issuances.FirstOrDefault(
            issuance => issuance.Status == RequisitionIssuanceStatus.Issued);
    }

    private static void ValidateRequestShape(
        CreateRequisitionIssuanceRequest request)
    {
        if (request.Items is null || request.Items.Count == 0)
            throw new ArgumentException(
                "At least one issuance item is required.",
                nameof(request));

        if (request.Items.Any(item =>
                item.RequisitionItemId == Guid.Empty))
        {
            throw new ArgumentException(
                "Every issuance item must reference a requisition item.",
                nameof(request));
        }

        if (request.Items.Any(item =>
                item.StorageLocationId == Guid.Empty))
        {
            throw new ArgumentException(
                "Every issuance item must reference a storage location.",
                nameof(request));
        }

        if (request.Items.Any(item => item.QuantityIssued <= 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "Every issued quantity must be greater than zero.");
        }

        if (request.Items
                .Select(item => item.RequisitionItemId)
                .Distinct()
                .Count() != request.Items.Count)
        {
            throw new InvalidOperationException(
                "A requisition item cannot appear more than once in an " +
                "issuance document.");
        }
    }

    private static void ValidateRequisition(Requisition requisition)
    {
        if (requisition.Items.Count == 0)
            throw new InvalidOperationException(
                "A requisition must contain at least one item before it can " +
                "be issued.");

        switch (requisition.Status)
        {
            case RequisitionStatus.Approved:
            case RequisitionStatus.FulfillmentInProgress:
                return;

            case RequisitionStatus.Cancelled:
                throw new InvalidOperationException(
                    "A cancelled requisition cannot be issued.");

            case RequisitionStatus.Rejected:
                throw new InvalidOperationException(
                    "A rejected requisition cannot be issued.");

            case RequisitionStatus.Fulfilled:
                throw new InvalidOperationException(
                    "A fulfilled requisition cannot be issued again.");

            default:
                throw new InvalidOperationException(
                    "Only approved requisitions can be issued. " +
                    $"The requisition is currently '{requisition.Status}'.");
        }
    }

    private static IReadOnlyCollection<IssuanceLine> BuildLines(
        Requisition requisition,
        CreateRequisitionIssuanceRequest request)
    {
        var requisitionItems = requisition.Items.ToDictionary(
            item => item.Id);

        var suppliedRequisitionItemIds = request.Items
            .Select(item => item.RequisitionItemId)
            .ToHashSet();

        var missing = requisition.Items
            .Where(item => !suppliedRequisitionItemIds.Contains(item.Id))
            .ToArray();

        if (missing.Length > 0)
        {
            throw new InvalidOperationException(
                "Phase 4 supports one complete issuance of the remaining " +
                "approved quantities. The issuance must include every " +
                "requisition item: " +
                string.Join(", ", missing.Select(item => item.Id)) + ".");
        }

        var lines = new List<IssuanceLine>(request.Items.Count);
        var seenItemLocations = new HashSet<(Guid, Guid)>();

        foreach (var requestedLine in request.Items)
        {
            if (!requisitionItems.TryGetValue(
                    requestedLine.RequisitionItemId,
                    out var requisitionItem))
            {
                throw new InvalidOperationException(
                    $"Requisition item '{requestedLine.RequisitionItemId}' " +
                    $"does not belong to requisition " +
                    $"'{requisition.RequisitionNumber}'.");
            }

            var remaining = requisitionItem.QuantityRequested -
                            requisitionItem.FulfilledQuantity;

            if (remaining <= 0)
            {
                throw new InvalidOperationException(
                    $"Requisition item '{requisitionItem.Id}' has already " +
                    "been fulfilled.");
            }

            if (requestedLine.QuantityIssued != remaining)
            {
                throw new InvalidOperationException(
                    "Phase 4 supports one complete issuance of the remaining " +
                    $"approved quantities. Requisition item " +
                    $"'{requisitionItem.Id}' must be issued in full: " +
                    $"remaining quantity is {remaining}, requested " +
                    $"{requestedLine.QuantityIssued}.");
            }

            if (!seenItemLocations.Add((
                    requisitionItem.InventoryItemId,
                    requestedLine.StorageLocationId)))
            {
                throw new InvalidOperationException(
                    "The same inventory item and storage location cannot " +
                    "appear more than once in an issuance document.");
            }

            lines.Add(new IssuanceLine(
                requisitionItem.Id,
                requisitionItem.InventoryItemId,
                requestedLine.StorageLocationId,
                requestedLine.QuantityIssued));
        }

        return lines;
    }

    private async Task<RequisitionIssuanceDetailResponse> MapDetailAsync(
        RequisitionIssuance issuance,
        CancellationToken cancellationToken)
    {
        var requisition = await _requisitionRepository.GetByIdAsync(
            issuance.RequisitionId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Requisition '{issuance.RequisitionId}' was not found.");

        var approvals = await _approvalSummaryProvider.GetSummariesAsync(
            [requisition.Id],
            cancellationToken);

        var approval = approvals.GetValueOrDefault(requisition.Id);

        var employeeIds = new List<Guid>
        {
            requisition.RequestedByEmployeeId,
            issuance.IssuedByEmployeeId
        };

        if (requisition.ReceivedByEmployeeId is Guid receivedBy)
            employeeIds.Add(receivedBy);

        if (approval?.ApprovedByEmployeeId is Guid approvedBy)
            employeeIds.Add(approvedBy);

        var employees = await _organizationDirectory.GetEmployeesAsync(
            employeeIds.Distinct().ToArray(),
            cancellationToken);

        var departments = await _organizationDirectory.GetDepartmentsAsync(
            [requisition.DepartmentId],
            cancellationToken);

        // The inventory adapter uses one scoped Inventory DbContext, so its
        // calls are awaited sequentially rather than executed in parallel.
        var inventoryItems = await _inventoryService.GetItemsAsync(
            issuance.Items
                .Select(item => item.InventoryItemId)
                .Distinct()
                .ToArray(),
            cancellationToken);

        var storageLocations = await _inventoryService.GetStorageLocationsAsync(
            issuance.Items
                .Select(item => item.StorageLocationId)
                .Distinct()
                .ToArray(),
            cancellationToken);

        var department = departments.GetValueOrDefault(
            requisition.DepartmentId);

        var approvedByEmployee = approval?.ApprovedByEmployeeId is Guid id
            ? employees.GetValueOrDefault(id)
            : null;

        return new RequisitionIssuanceDetailResponse(
            issuance.Id,
            issuance.IssuanceNumber,
            requisition.Id,
            requisition.RequisitionNumber,
            department?.Code,
            ToParty(employees.GetValueOrDefault(
                requisition.RequestedByEmployeeId)),
            ToParty(approvedByEmployee),
            ToParty(employees.GetValueOrDefault(
                issuance.IssuedByEmployeeId)),
            requisition.ReceivedByEmployeeId is Guid receivedEmployeeId
                ? ToParty(employees.GetValueOrDefault(receivedEmployeeId))
                : null,
            issuance.IssuedAtUtc,
            issuance.Status.ToString(),
            issuance.Remarks,
            issuance.Items
                .Select(item =>
                {
                    var inventoryItem = inventoryItems.GetValueOrDefault(
                        item.InventoryItemId);

                    var location = storageLocations.GetValueOrDefault(
                        item.StorageLocationId);

                    return new RequisitionIssuanceDetailItemResponse(
                        item.Id,
                        item.RequisitionItemId,
                        item.InventoryItemId,
                        inventoryItem?.StockNumber,
                        inventoryItem?.Name,
                        inventoryItem?.UnitOfMeasure,
                        item.StorageLocationId,
                        location?.Code,
                        location?.Name,
                        location?.WarehouseCode,
                        location?.WarehouseName,
                        item.QuantityIssued);
                })
                .ToArray());
    }

    private static RequisitionIssuanceResponse MapResponse(
        RequisitionIssuance issuance)
    {
        return new RequisitionIssuanceResponse(
            issuance.Id,
            issuance.IssuanceNumber,
            issuance.RequisitionId,
            issuance.IssuedByEmployeeId,
            issuance.IssuedAtUtc,
            issuance.Status.ToString(),
            issuance.Remarks,
            issuance.CreatedAtUtc,
            issuance.Items
                .Select(item => new RequisitionIssuanceItemResponse(
                    item.Id,
                    item.RequisitionItemId,
                    item.InventoryItemId,
                    item.StorageLocationId,
                    item.QuantityIssued))
                .ToArray());
    }

    private static RequisitionPartyResponse? ToParty(
        RequisitionEmployeeInfo? employee)
    {
        return employee is null
            ? null
            : new RequisitionPartyResponse(
                employee.EmployeeId,
                employee.EmployeeNumber,
                employee.DisplayName);
    }

    private sealed record IssuanceLine(
        Guid RequisitionItemId,
        Guid InventoryItemId,
        Guid StorageLocationId,
        decimal QuantityIssued);
}
