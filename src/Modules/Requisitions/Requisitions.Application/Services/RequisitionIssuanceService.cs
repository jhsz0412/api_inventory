using BuildingBlocks.Application.Security;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace Requisitions.Application.Services;

/// <summary>
/// Coordinates the warehouse issuance document with the Inventory module.
/// A requisition may be issued partially and repeatedly; each issuance
/// document deducts stock once and accumulates the fulfilled quantities.
/// </summary>
public sealed class RequisitionIssuanceService : IRequisitionIssuanceService
{
    private readonly IRequisitionRepository _requisitionRepository;
    private readonly IRequisitionIssuanceRepository _issuanceRepository;
    private readonly IRequisitionIssuanceInventoryService _inventoryService;
    private readonly IRequisitionIssuanceUnitOfWork _unitOfWork;
    private readonly IRequisitionOrganizationDirectory _organizationDirectory;
    private readonly IRequisitionApprovalSummaryProvider _approvalSummaryProvider;
    private readonly IAccessContextProvider _accessContextProvider;
    private readonly IProcessingDepartmentDirectory _processingDepartmentDirectory;
    private readonly IRequisitionFulfillmentNotificationSink? _notificationSink;

    public RequisitionIssuanceService(
        IRequisitionRepository requisitionRepository,
        IRequisitionIssuanceRepository issuanceRepository,
        IRequisitionIssuanceInventoryService inventoryService,
        IRequisitionIssuanceUnitOfWork unitOfWork,
        IRequisitionOrganizationDirectory organizationDirectory,
        IRequisitionApprovalSummaryProvider approvalSummaryProvider,
        IAccessContextProvider accessContextProvider,
        IProcessingDepartmentDirectory processingDepartmentDirectory,
        IRequisitionFulfillmentNotificationSink? notificationSink = null)
    {
        _requisitionRepository = requisitionRepository;
        _issuanceRepository = issuanceRepository;
        _inventoryService = inventoryService;
        _unitOfWork = unitOfWork;
        _organizationDirectory = organizationDirectory;
        _approvalSummaryProvider = approvalSummaryProvider;
        _accessContextProvider = accessContextProvider;
        _processingDepartmentDirectory = processingDepartmentDirectory;
        _notificationSink = notificationSink;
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

        // Issuing stock is a department-scoped write. Reject before the replay
        // check so another department's requisition is treated as not found.
        await EnsureRequisitionIsWritableAsync(
            requisitionId,
            cancellationToken);

        // Replaying the same request must return the already-issued document
        // without deducting stock again.
        var existing = await _issuanceRepository.GetByRequestIdAsync(
            requisitionId,
            request.RequestId,
            cancellationToken);

        if (existing is not null)
        {
            EnsureReplayMatchesRequest(existing, request);

            return await MapDetailAsync(existing, cancellationToken);
        }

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

        var detail = await MapDetailAsync(issuance, cancellationToken);

        // The issuance, its stock deduction and the requisition status are
        // committed unless this save is nested inside a larger workflow
        // transaction. In that case the outer owner commits later and raises
        // the notification itself.
        if (!_unitOfWork.IsInsideOuterTransaction)
        {
            await NotifyIssuedAsync(
                issuance,
                issuedByEmployeeId,
                cancellationToken);
        }

        return detail;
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

        if (!await CanReadRequisitionAsync(
                requisitionId,
                cancellationToken))
        {
            return [];
        }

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

        if (issuance is null)
            return null;

        // Resolve ownership through the parent requisition. Another
        // department's issuance is reported as not found.
        if (!await CanReadRequisitionAsync(
                issuance.RequisitionId,
                cancellationToken))
        {
            return null;
        }

        return await MapDetailAsync(issuance, cancellationToken);
    }

    public async Task<RequisitionIssuanceDetailResponse?>
        GetByIdForIntegrationAsync(
            Guid issuanceId,
            CancellationToken cancellationToken = default)
    {
        if (issuanceId == Guid.Empty)
            throw new ArgumentException(
                "Issuance ID is required.",
                nameof(issuanceId));

        // Trusted cross-module read. The calling integration decides access.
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

        // This is a trusted cross-module read used by the Delivery integration
        // to prevent double deduction. It is not a caller-facing lookup, so it
        // stays intentionally unscoped; callers never see the result directly
        // as requisition data.
        return _issuanceRepository.HasIssuedDocumentAsync(
            requisitionId,
            cancellationToken);
    }

    /// <summary>
    /// Resolves read visibility through the parent requisition. A missing
    /// access context or department denies access; data.global.read allows
    /// cross-department reads.
    /// </summary>
    private async Task<bool> CanReadRequisitionAsync(
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (access is null)
            return false;

        if (access.HasGlobalAccess)
        {
            return await _requisitionRepository.GetByIdAsync(
                requisitionId,
                cancellationToken) is not null;
        }

        if (access.DepartmentId is null)
            return false;

        // The designated centralized processing department may read the
        // issuance history of any requisition it processes.
        var processingDepartmentId =
            await _processingDepartmentDirectory.GetProcessingDepartmentIdAsync(
                cancellationToken);

        if (processingDepartmentId.HasValue &&
            access.DepartmentId.Value == processingDepartmentId.Value)
        {
            return await _requisitionRepository.GetByIdAsync(
                requisitionId,
                cancellationToken) is not null;
        }

        return await _requisitionRepository.GetByIdInDepartmentAsync(
            requisitionId,
            access.DepartmentId.Value,
            cancellationToken) is not null;
    }

    /// <summary>
    /// Warehouse work is a department-scoped write. The caller must belong to
    /// the requisition's own department. Read visibility from data.global.read
    /// never authorizes an issuance mutation. The functional issuance
    /// permission is enforced by the controller policy. A missing access
    /// context or department, or another department's requisition, denies the
    /// operation.
    /// </summary>
    private async Task EnsureRequisitionIsWritableAsync(
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        if (!await CanWriteRequisitionAsync(
                requisitionId,
                cancellationToken))
        {
            throw new KeyNotFoundException(
                $"Requisition '{requisitionId}' was not found.");
        }
    }

    /// <summary>
    /// Resolves warehouse issuance write authorization. Centralized
    /// fulfillment means only an employee of the designated processing
    /// department may issue stock, including for another department's
    /// requisition. The System Administrator may issue regardless of department.
    /// The controller policy enforces the functional permission. When no
    /// processing department is designated, non-global issuance is denied.
    /// </summary>
    private async Task<bool> CanWriteRequisitionAsync(
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (access is null)
            return false;

        if (access.IsSystemAdministrator)
        {
            return await _requisitionRepository.GetByIdAsync(
                requisitionId,
                cancellationToken) is not null;
        }

        if (access.DepartmentId is null)
            return false;

        var processingDepartmentId =
            await _processingDepartmentDirectory.GetProcessingDepartmentIdAsync(
                cancellationToken);

        if (processingDepartmentId is null ||
            access.DepartmentId.Value != processingDepartmentId.Value)
        {
            return false;
        }

        return await _requisitionRepository.GetByIdAsync(
            requisitionId,
            cancellationToken) is not null;
    }

    private async Task<RequisitionIssuance> CreateIssuanceAsync(
        Guid requisitionId,
        CreateRequisitionIssuanceRequest request,
        Guid issuedByEmployeeId,
        string issuanceNumber,
        CancellationToken cancellationToken)
    {
        // The lock is transaction-scoped and serializes issuance for this
        // requisition. Concurrent requests therefore read the quantities
        // committed by the request that ran before them.
        await _issuanceRepository.AcquireIssuanceLockAsync(
            requisitionId,
            cancellationToken);

        // The replay check is repeated inside the transaction so a concurrent
        // retry cannot create a second document for the same request.
        var existing = await _issuanceRepository.GetByRequestIdAsync(
            requisitionId,
            request.RequestId,
            cancellationToken);

        if (existing is not null)
        {
            EnsureReplayMatchesRequest(existing, request);

            return existing;
        }

        // The requisition is loaded only after the lock is held so the
        // cumulative fulfilled quantities are the latest committed values.
        var requisition = await _requisitionRepository.GetByIdAsync(
            requisitionId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Requisition '{requisitionId}' was not found.");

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
            request.RequestId,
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

        // Accumulates the issued quantities and marks the requisition
        // fulfilled only when every item has zero remaining quantity.
        requisition.ApplyIssuance(
            lines.ToDictionary(
                line => line.RequisitionItemId,
                line => line.QuantityIssued));

        // Persists the issuance document, its items, the accumulated
        // fulfillment quantities, and the requisition status in the same
        // transaction as the stock deduction.
        await _requisitionRepository.SaveChangesAsync(cancellationToken);

        return issuance;
    }

    private static void ValidateRequestShape(
        CreateRequisitionIssuanceRequest request)
    {
        if (request.RequestId == Guid.Empty)
            throw new ArgumentException(
                "A request idempotency identifier is required.",
                nameof(request));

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

    /// <summary>
    /// A request idempotency identifier may only replay the payload it was
    /// originally used for. Reusing it with different quantities or lines is a
    /// client mistake, not a replay, and must not silently return the original
    /// document.
    /// </summary>
    private static void EnsureReplayMatchesRequest(
        RequisitionIssuance existing,
        CreateRequisitionIssuanceRequest request)
    {
        var existingLines = existing.Items
            .Select(item => (
                item.RequisitionItemId,
                item.StorageLocationId,
                item.QuantityIssued))
            .OrderBy(line => line.RequisitionItemId)
            .ThenBy(line => line.StorageLocationId)
            .ThenBy(line => line.QuantityIssued)
            .ToArray();

        var requestedLines = request.Items
            .Select(item => (
                item.RequisitionItemId,
                item.StorageLocationId,
                item.QuantityIssued))
            .OrderBy(line => line.RequisitionItemId)
            .ThenBy(line => line.StorageLocationId)
            .ThenBy(line => line.QuantityIssued)
            .ToArray();

        if (!existingLines.SequenceEqual(requestedLines))
            throw new InvalidOperationException(
                "The request idempotency identifier was already used for a " +
                "different issuance payload. Use a new request identifier for " +
                "a new issuance.");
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

        // Lines that are not being issued may be omitted, so no requisition
        // item is required to appear in this document.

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

            var remaining = requisitionItem.RemainingQuantity;

            if (remaining <= 0)
            {
                throw new InvalidOperationException(
                    $"Requisition item '{requisitionItem.Id}' has already " +
                    "been fulfilled.");
            }

            if (requestedLine.QuantityIssued > remaining)
            {
                throw new InvalidOperationException(
                    $"The issued quantity {requestedLine.QuantityIssued} " +
                    $"cannot exceed the remaining quantity {remaining} for " +
                    $"requisition item '{requisitionItem.Id}'.");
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

    private async Task NotifyIssuedAsync(
        RequisitionIssuance issuance,
        Guid actorEmployeeId,
        CancellationToken cancellationToken)
    {
        if (_notificationSink is null)
            return;

        try
        {
            var requisition = await _requisitionRepository.GetByIdAsync(
                issuance.RequisitionId,
                cancellationToken);

            if (requisition is null)
                return;

            var isFullyFulfilled = requisition.Status == RequisitionStatus.Fulfilled;

            await _notificationSink.NotifyAsync(
                new RequisitionFulfillmentNotification(
                    isFullyFulfilled
                        ? RequisitionFulfillmentNotificationKind.FullyIssued
                        : RequisitionFulfillmentNotificationKind.PartiallyIssued,
                    requisition.Id,
                    issuance.Id,
                    issuance.IssuanceNumber,
                    actorEmployeeId,
                    IsFullyFulfilled: isFullyFulfilled,
                    IssuedByEmployeeId: issuance.IssuedByEmployeeId),
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Intentionally ignored: the issuance is already committed.
        }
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
