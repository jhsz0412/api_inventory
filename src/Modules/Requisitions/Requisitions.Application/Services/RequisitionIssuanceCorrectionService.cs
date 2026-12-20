using BuildingBlocks.Application.Security;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace Requisitions.Application.Services;

/// <summary>
/// Coordinates the creation and lookup of issuance correction
/// documents against a warehouse issuance document.
/// </summary>
public sealed class RequisitionIssuanceCorrectionService
    : IRequisitionIssuanceCorrectionService
{
    private readonly IRequisitionIssuanceRepository _issuanceRepository;
    private readonly IRequisitionIssuanceCorrectionRepository _correctionRepository;
    private readonly IRequisitionIssuanceReturnRepository _returnRepository;
    private readonly IRequisitionCorrectionNumberSequenceRepository _correctionSequenceRepository;
    private readonly IRequisitionIssuanceInventoryService _inventoryService;
    private readonly IRequisitionIssuanceUnitOfWork _unitOfWork;
    private readonly IRequisitionRepository _requisitionRepository;
    private readonly IAccessContextProvider _accessContextProvider;
    private readonly IRequisitionFulfillmentNotificationSink? _notificationSink;

    public RequisitionIssuanceCorrectionService(
        IRequisitionIssuanceRepository issuanceRepository,
        IRequisitionIssuanceCorrectionRepository correctionRepository,
        IRequisitionIssuanceReturnRepository returnRepository,
        IRequisitionCorrectionNumberSequenceRepository correctionSequenceRepository,
        IRequisitionIssuanceInventoryService inventoryService,
        IRequisitionIssuanceUnitOfWork unitOfWork,
        IRequisitionRepository requisitionRepository,
        IAccessContextProvider accessContextProvider,
        IRequisitionFulfillmentNotificationSink? notificationSink = null)
    {
        _issuanceRepository = issuanceRepository;
        _correctionRepository = correctionRepository;
        _returnRepository = returnRepository;
        _correctionSequenceRepository = correctionSequenceRepository;
        _inventoryService = inventoryService;
        _unitOfWork = unitOfWork;
        _requisitionRepository = requisitionRepository;
        _accessContextProvider = accessContextProvider;
        _notificationSink = notificationSink;
    }

    public async Task<RequisitionIssuanceCorrectionResponse> CreateAsync(
        Guid issuanceId,
        CreateRequisitionIssuanceCorrectionRequest request,
        Guid correctedByEmployeeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (issuanceId == Guid.Empty)
        {
            throw new ArgumentException(
                "Issuance ID is required.",
                nameof(issuanceId));
        }

        if (correctedByEmployeeId == Guid.Empty)
        {
            throw new ArgumentException(
                "The correcting employee is required.",
                nameof(correctedByEmployeeId));
        }

        ValidateRequestShape(request);

        var issuance = await _issuanceRepository.GetByIdAsync(
            issuanceId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Issuance '{issuanceId}' was not found.");

        // Correcting an issuance is a department-scoped write. Resolve the
        // parent requisition ownership before the issuance state is examined,
        // so another department's issuance always reports not found regardless
        // of its status. This prevents existence and state disclosure.
        await EnsureRequisitionIsWritableAsync(
            issuance.RequisitionId,
            cancellationToken);

        EnsureIssuanceIsIssued(issuance);

        // Replaying the same request must return the already-created
        // correction without adjusting stock again.
        var existing = await _correctionRepository.GetByRequestIdAsync(
            issuance.RequisitionId,
            request.RequestId,
            cancellationToken);

        if (existing is not null)
        {
            EnsureCorrectionReplayMatchesRequest(existing, request);

            return MapResponse(existing);
        }

        var now = DateTime.UtcNow;

        // The sequence is reserved outside the correction transaction.
        // A gap is acceptable; reusing a correction number is not.
        var sequence = await _correctionSequenceRepository.GetNextMonthlySequenceAsync(
            now.Year,
            now.Month,
            cancellationToken);

        var referenceNumber = RequisitionCorrectionNumberSequence.FormatNumber(
            now.Year,
            now.Month,
            sequence);

        var correction = await _unitOfWork.ExecuteAsync(
            token => CreateCorrectionAsync(
                issuance,
                request,
                correctedByEmployeeId,
                referenceNumber,
                token),
            cancellationToken);

        // The correction and its compensating stock movements are committed.
        // The requester and the employee responsible for the original issuance
        // are told.
        await NotifyCorrectedAsync(
            correction,
            issuance,
            correctedByEmployeeId,
            cancellationToken);

        return MapResponse(correction);
    }

    public async Task<IReadOnlyCollection<RequisitionIssuanceCorrectionResponse>>
        GetByIssuanceIdAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default)
    {
        if (issuanceId == Guid.Empty)
        {
            throw new ArgumentException(
                "Issuance ID is required.",
                nameof(issuanceId));
        }

        var issuance = await _issuanceRepository.GetByIdAsync(
            issuanceId,
            cancellationToken);

        if (issuance is null ||
            !await CanReadRequisitionAsync(
                issuance.RequisitionId,
                cancellationToken))
        {
            return [];
        }

        var corrections = await _correctionRepository.GetByIssuanceIdAsync(
            issuanceId,
            cancellationToken);

        return corrections.Select(MapResponse).ToArray();
    }

    public async Task<RequisitionIssuanceCorrectionResponse?> GetByIdAsync(
        Guid correctionId,
        CancellationToken cancellationToken = default)
    {
        if (correctionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Correction ID is required.",
                nameof(correctionId));
        }

        var correction = await _correctionRepository.GetByIdAsync(
            correctionId,
            cancellationToken);

        if (correction is null ||
            !await CanReadRequisitionAsync(
                correction.RequisitionId,
                cancellationToken))
        {
            return null;
        }

        return MapResponse(correction);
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

        return await _requisitionRepository.GetByIdInDepartmentAsync(
            requisitionId,
            access.DepartmentId.Value,
            cancellationToken) is not null;
    }

    /// <summary>
    /// Warehouse corrections are a department-scoped write. The caller must
    /// belong to the parent requisition's own department. Read visibility from
    /// data.global.read never authorizes a correction. The functional
    /// correction permission is enforced by the controller policy. A missing
    /// access context or department, or another department's requisition,
    /// denies the operation.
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
    /// Resolves write authorization through the parent requisition. Only the
    /// caller's own department qualifies; data.global.read widens read
    /// visibility only and is intentionally ignored here.
    /// </summary>
    private async Task<bool> CanWriteRequisitionAsync(
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (access?.DepartmentId is null)
            return false;

        return await _requisitionRepository.GetByIdInDepartmentAsync(
            requisitionId,
            access.DepartmentId.Value,
            cancellationToken) is not null;
    }

    private async Task<RequisitionIssuanceCorrection> CreateCorrectionAsync(
        RequisitionIssuance issuance,
        CreateRequisitionIssuanceCorrectionRequest request,
        Guid correctedByEmployeeId,
        string referenceNumber,
        CancellationToken cancellationToken)
    {
        // The lock is transaction-scoped and serializes corrections
        // for this requisition.
        await _issuanceRepository.AcquireIssuanceLockAsync(
            issuance.RequisitionId,
            cancellationToken);

        // The replay check is repeated inside the transaction so a
        // concurrent retry cannot create a second correction.
        var existing = await _correctionRepository.GetByRequestIdAsync(
            issuance.RequisitionId,
            request.RequestId,
            cancellationToken);

        if (existing is not null)
        {
            EnsureCorrectionReplayMatchesRequest(existing, request);

            return existing;
        }

        EnsureIssuanceIsIssued(issuance);

        var issuanceItems = issuance.Items.ToDictionary(
            item => item.Id);

        var lines = new List<(CreateRequisitionIssuanceCorrectionItemRequest Requested, RequisitionIssuanceItem IssuanceItem)>();

        foreach (var requested in request.Items)
        {
            if (!issuanceItems.TryGetValue(
                    requested.IssuanceItemId,
                    out var issuanceItem))
            {
                throw new InvalidOperationException(
                    $"Issuance item '{requested.IssuanceItemId}' does " +
                    $"not belong to issuance '{issuance.IssuanceNumber}'.");
            }

            lines.Add((requested, issuanceItem));
        }

        // Each issuance item can be corrected at most once.
        var issuanceItemIds = issuance.Items
            .Select(item => item.Id)
            .ToArray();

        var existingCorrectionItems =
            await _correctionRepository.GetItemsByIssuanceItemIdsAsync(
                issuanceItemIds,
                cancellationToken);

        var correctedIssuanceItemIds = new HashSet<Guid>(
            existingCorrectionItems.Select(item => item.IssuanceItemId));

        foreach (var (requested, _) in lines)
        {
            if (correctedIssuanceItemIds.Contains(requested.IssuanceItemId))
            {
                throw new InvalidOperationException(
                    $"Issuance item '{requested.IssuanceItemId}' has " +
                    "already been corrected.");
            }
        }

        // The cumulative returned quantity per issuance item limits how
        // far the corrected quantity may be reduced. Returning more than
        // was finally issued must stay impossible.
        var existingReturnItems =
            await _returnRepository.GetItemsByIssuanceItemIdsAsync(
                issuanceItemIds,
                cancellationToken);

        var returnedQuantities = existingReturnItems
            .GroupBy(item => item.IssuanceItemId)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => item.QuantityReturned));

        foreach (var (requested, issuanceItem) in lines)
        {
            if (requested.CorrectedQuantity == issuanceItem.QuantityIssued)
            {
                throw new InvalidOperationException(
                    $"A correction must change the issued quantity " +
                    $"for issuance item '{issuanceItem.Id}'.");
            }

            var alreadyReturned = returnedQuantities.TryGetValue(
                issuanceItem.Id,
                out var returned)
                ? returned
                : 0m;

            if (requested.CorrectedQuantity < alreadyReturned)
            {
                throw new InvalidOperationException(
                    $"The corrected quantity for issuance item " +
                    $"'{issuanceItem.Id}' cannot be lower than the " +
                    $"{alreadyReturned} already returned.");
            }
        }

        var correction = new RequisitionIssuanceCorrection(
            referenceNumber,
            issuance.RequisitionId,
            issuance.Id,
            request.RequestId,
            correctedByEmployeeId,
            request.Remarks);

        foreach (var (requested, issuanceItem) in lines)
        {
            correction.AddItem(new RequisitionIssuanceCorrectionItem(
                correction.Id,
                requested.IssuanceItemId,
                issuanceItem.QuantityIssued,
                requested.CorrectedQuantity));
        }

        await _correctionRepository.AddAsync(
            correction,
            cancellationToken);

        // A correction creates exactly one compensating stock
        // movement per corrected line. A lower corrected quantity means
        // the original issuance deducted too much, so the difference is
        // received back (StockIn). A higher corrected quantity means
        // more stock was actually issued, so the difference is deducted
        // (StockOut).
        var receiptLines = new List<RequisitionIssuanceStockLine>();
        var issueLines = new List<RequisitionIssuanceStockLine>();

        var index = 0;

        foreach (var correctionItem in correction.Items)
        {
            index++;

            var issuanceItem = issuanceItems[correctionItem.IssuanceItemId];

            // The compensating movement uses the storage location of
            // the original issuance line.
            var movementReference =
                $"{correction.ReferenceNumber}-{index}";

            if (correctionItem.Difference < 0)
            {
                receiptLines.Add(new RequisitionIssuanceStockLine(
                    issuanceItem.InventoryItemId,
                    issuanceItem.StorageLocationId,
                    -correctionItem.Difference,
                    movementReference,
                    $"Correction {correction.ReferenceNumber} against " +
                    $"issuance {issuance.IssuanceNumber}"));
            }
            else
            {
                issueLines.Add(new RequisitionIssuanceStockLine(
                    issuanceItem.InventoryItemId,
                    issuanceItem.StorageLocationId,
                    correctionItem.Difference,
                    movementReference,
                    $"Correction {correction.ReferenceNumber} against " +
                    $"issuance {issuance.IssuanceNumber}"));
            }
        }

        if (receiptLines.Count > 0)
        {
            await _inventoryService.ReturnStockAtLocationAsync(
                receiptLines,
                cancellationToken);
        }

        if (issueLines.Count > 0)
        {
            await _inventoryService.IssueStockAtLocationAsync(
                issueLines,
                cancellationToken);
        }

        // Persist the correction document and its items. The
        // compensating stock movements were already persisted by
        // the Inventory module.
        await _correctionRepository.SaveChangesAsync(
            cancellationToken);

        return correction;
    }

    private static void ValidateRequestShape(
        CreateRequisitionIssuanceCorrectionRequest request)
    {
        if (request.RequestId == Guid.Empty)
        {
            throw new ArgumentException(
                "A request idempotency identifier is required.",
                nameof(request.RequestId));
        }

        if (request.Items is null || request.Items.Count == 0)
        {
            throw new ArgumentException(
                "At least one correction item is required.",
                nameof(request.Items));
        }

        if (request.Items.Any(item =>
                item.IssuanceItemId == Guid.Empty))
        {
            throw new ArgumentException(
                "Every correction item must reference an issuance item.",
                nameof(request.Items));
        }

        if (request.Items.Any(item =>
                item.CorrectedQuantity <= 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "Every corrected quantity must be greater than zero.");
        }

        if (request.Items
                .Select(item => item.IssuanceItemId)
                .Distinct()
                .Count() != request.Items.Count)
        {
            throw new InvalidOperationException(
                "An issuance item cannot appear more than once in a " +
                "correction document.");
        }
    }

    /// <summary>
    /// A request idempotency identifier may only replay the payload it
    /// was originally used for.
    /// </summary>
    private static void EnsureCorrectionReplayMatchesRequest(
        RequisitionIssuanceCorrection existing,
        CreateRequisitionIssuanceCorrectionRequest request)
    {
        var existingLines = existing.Items
            .Select(item => (
                item.IssuanceItemId,
                item.CorrectedQuantity))
            .OrderBy(line => line.IssuanceItemId)
            .ThenBy(line => line.CorrectedQuantity)
            .ToArray();

        var requestedLines = request.Items
            .Select(item => (
                item.IssuanceItemId,
                item.CorrectedQuantity))
            .OrderBy(line => line.IssuanceItemId)
            .ThenBy(line => line.CorrectedQuantity)
            .ToArray();

        if (!existingLines.SequenceEqual(requestedLines))
        {
            throw new InvalidOperationException(
                "The request idempotency identifier was already used " +
                "for a different correction payload. Use a new " +
                "request identifier for a new correction.");
        }
    }

    private static void EnsureIssuanceIsIssued(
        RequisitionIssuance issuance)
    {
        if (issuance.Status != RequisitionIssuanceStatus.Issued)
        {
            throw new InvalidOperationException(
                $"Issuance '{issuance.IssuanceNumber}' is not issued " +
                "and cannot be corrected against.");
        }
    }

    private async Task NotifyCorrectedAsync(
        RequisitionIssuanceCorrection correction,
        RequisitionIssuance issuance,
        Guid actorEmployeeId,
        CancellationToken cancellationToken)
    {
        if (_notificationSink is null)
            return;

        try
        {
            await _notificationSink.NotifyAsync(
                new RequisitionFulfillmentNotification(
                    RequisitionFulfillmentNotificationKind.IssuanceCorrected,
                    correction.RequisitionId,
                    correction.Id,
                    correction.ReferenceNumber,
                    actorEmployeeId,
                    IssuedByEmployeeId: issuance.IssuedByEmployeeId,
                    SourceDocumentNumber: issuance.IssuanceNumber),
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Intentionally ignored: the correction is already committed.
        }
    }

    private static RequisitionIssuanceCorrectionResponse MapResponse(
        RequisitionIssuanceCorrection correction)
    {
        return new RequisitionIssuanceCorrectionResponse(
            correction.Id,
            correction.ReferenceNumber,
            correction.RequisitionId,
            correction.IssuanceDocumentId,
            correction.CorrectedByEmployeeId,
            correction.CorrectedAtUtc,
            correction.Remarks,
            correction.CreatedAtUtc,
            correction.Items
                .Select(item => new RequisitionIssuanceCorrectionItemResponse(
                    item.Id,
                    item.IssuanceItemId,
                    item.OriginalQuantity,
                    item.CorrectedQuantity,
                    item.Difference))
                .ToArray());
    }
}
