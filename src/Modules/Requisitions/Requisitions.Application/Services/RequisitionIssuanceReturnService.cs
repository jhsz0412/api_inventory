using BuildingBlocks.Application.Security;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace Requisitions.Application.Services;

/// <summary>
/// Coordinates the creation and lookup of warehouse return documents
/// against a warehouse issuance document.
/// </summary>
public sealed class RequisitionIssuanceReturnService : IRequisitionIssuanceReturnService
{
    private readonly IRequisitionIssuanceRepository _issuanceRepository;
    private readonly IRequisitionIssuanceReturnRepository _returnRepository;
    private readonly IRequisitionIssuanceCorrectionRepository _correctionRepository;
    private readonly IRequisitionReturnNumberSequenceRepository _returnSequenceRepository;
    private readonly IRequisitionIssuanceInventoryService _inventoryService;
    private readonly IRequisitionIssuanceUnitOfWork _unitOfWork;
    private readonly IRequisitionRepository _requisitionRepository;
    private readonly IAccessContextProvider _accessContextProvider;

    public RequisitionIssuanceReturnService(
        IRequisitionIssuanceRepository issuanceRepository,
        IRequisitionIssuanceReturnRepository returnRepository,
        IRequisitionIssuanceCorrectionRepository correctionRepository,
        IRequisitionReturnNumberSequenceRepository returnSequenceRepository,
        IRequisitionIssuanceInventoryService inventoryService,
        IRequisitionIssuanceUnitOfWork unitOfWork,
        IRequisitionRepository requisitionRepository,
        IAccessContextProvider accessContextProvider)
    {
        _issuanceRepository = issuanceRepository;
        _returnRepository = returnRepository;
        _correctionRepository = correctionRepository;
        _returnSequenceRepository = returnSequenceRepository;
        _inventoryService = inventoryService;
        _unitOfWork = unitOfWork;
        _requisitionRepository = requisitionRepository;
        _accessContextProvider = accessContextProvider;
    }

    public async Task<RequisitionIssuanceReturnResponse> CreateAsync(
        Guid issuanceId,
        CreateRequisitionIssuanceReturnRequest request,
        Guid returnedByEmployeeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (issuanceId == Guid.Empty)
        {
            throw new ArgumentException(
                "Issuance ID is required.",
                nameof(issuanceId));
        }

        if (returnedByEmployeeId == Guid.Empty)
        {
            throw new ArgumentException(
                "The returning employee is required.",
                nameof(returnedByEmployeeId));
        }

        ValidateRequestShape(request);

        var issuance = await _issuanceRepository.GetByIdAsync(
            issuanceId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Issuance '{issuanceId}' was not found.");

        // Receiving returned stock is a department-scoped write. Resolve the
        // parent requisition ownership before the issuance state is examined,
        // so another department's issuance always reports not found regardless
        // of its status. This prevents existence and state disclosure.
        await EnsureRequisitionIsWritableAsync(
            issuance.RequisitionId,
            cancellationToken);

        EnsureIssuanceIsIssued(issuance);

        // Replaying the same request must return the already-created
        // return without receiving stock again.
        var existing = await _returnRepository.GetByRequestIdAsync(
            issuance.RequisitionId,
            request.RequestId,
            cancellationToken);

        if (existing is not null)
        {
            EnsureReturnReplayMatchesRequest(existing, request);

            return MapResponse(existing);
        }

        var now = DateTime.UtcNow;

        // The sequence is reserved outside the return transaction. A
        // gap is acceptable; reusing a return number is not.
        var sequence = await _returnSequenceRepository.GetNextMonthlySequenceAsync(
            now.Year,
            now.Month,
            cancellationToken);

        var referenceNumber = RequisitionReturnNumberSequence.FormatNumber(
            now.Year,
            now.Month,
            sequence);

        var returnDocument = await _unitOfWork.ExecuteAsync(
            token => CreateReturnAsync(
                issuance,
                request,
                returnedByEmployeeId,
                referenceNumber,
                token),
            cancellationToken);

        return MapResponse(returnDocument);
    }

    public async Task<IReadOnlyCollection<RequisitionIssuanceReturnResponse>>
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

        var returns = await _returnRepository.GetByIssuanceIdAsync(
            issuanceId,
            cancellationToken);

        return returns.Select(MapResponse).ToArray();
    }

    public async Task<RequisitionIssuanceReturnResponse?> GetByIdAsync(
        Guid returnId,
        CancellationToken cancellationToken = default)
    {
        if (returnId == Guid.Empty)
        {
            throw new ArgumentException(
                "Return ID is required.",
                nameof(returnId));
        }

        var returnDocument = await _returnRepository.GetByIdAsync(
            returnId,
            cancellationToken);

        if (returnDocument is null ||
            !await CanReadRequisitionAsync(
                returnDocument.RequisitionId,
                cancellationToken))
        {
            return null;
        }

        return MapResponse(returnDocument);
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
    /// Warehouse returns are a department-scoped write. The caller must belong
    /// to the parent requisition's own department. Read visibility from
    /// data.global.read never authorizes receiving returned stock. The
    /// functional return permission is enforced by the controller policy. A
    /// missing access context or department, or another department's
    /// requisition, denies the operation.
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

    private async Task<RequisitionIssuanceReturn> CreateReturnAsync(
        RequisitionIssuance issuance,
        CreateRequisitionIssuanceReturnRequest request,
        Guid returnedByEmployeeId,
        string referenceNumber,
        CancellationToken cancellationToken)
    {
        // The lock is transaction-scoped and serializes returns for
        // this requisition. Concurrent requests therefore see the
        // quantities committed by the request that ran before them.
        await _issuanceRepository.AcquireIssuanceLockAsync(
            issuance.RequisitionId,
            cancellationToken);

        // The replay check is repeated inside the transaction so a
        // concurrent retry cannot create a second return.
        var existing = await _returnRepository.GetByRequestIdAsync(
            issuance.RequisitionId,
            request.RequestId,
            cancellationToken);

        if (existing is not null)
        {
            EnsureReturnReplayMatchesRequest(existing, request);

            return existing;
        }

        EnsureIssuanceIsIssued(issuance);

        var issuanceItems = issuance.Items.ToDictionary(
            item => item.Id);

        var lines = new List<(CreateRequisitionIssuanceReturnItemRequest Requested, RequisitionIssuanceItem IssuanceItem)>();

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

        // The cumulative returned quantity per issuance item can never
        // exceed the effective issued quantity (the corrected quantity
        // when a correction exists, otherwise the original quantity).
        var issuanceItemIds = issuance.Items
            .Select(item => item.Id)
            .ToArray();

        var existingReturnItems =
            await _returnRepository.GetItemsByIssuanceItemIdsAsync(
                issuanceItemIds,
                cancellationToken);

        var returnedQuantities = existingReturnItems
            .GroupBy(item => item.IssuanceItemId)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => item.QuantityReturned));

        var existingCorrectionItems =
            await _correctionRepository.GetItemsByIssuanceItemIdsAsync(
                issuanceItemIds,
                cancellationToken);

        var correctedQuantities = existingCorrectionItems
            .ToDictionary(
                item => item.IssuanceItemId,
                item => item.CorrectedQuantity);

        foreach (var (requested, issuanceItem) in lines)
        {
            var effectiveQuantity = correctedQuantities.TryGetValue(
                issuanceItem.Id,
                out var corrected)
                ? corrected
                : issuanceItem.QuantityIssued;

            var alreadyReturned = returnedQuantities.TryGetValue(
                issuanceItem.Id,
                out var returned)
                ? returned
                : 0m;

            if (alreadyReturned + requested.QuantityReturned > effectiveQuantity)
            {
                throw new InvalidOperationException(
                    $"The cumulative returned quantity for issuance item " +
                    $"'{issuanceItem.Id}' would exceed the issued " +
                    $"quantity {effectiveQuantity}.");
            }
        }

        // Every target storage location must exist and be active before
        // any return document or stock receipt is created.
        var targetLocations =
            await _inventoryService.GetStorageLocationsAsync(
                request.Items
                    .Select(item => item.StorageLocationId)
                    .Distinct()
                    .ToArray(),
                cancellationToken);

        foreach (var requested in request.Items)
        {
            if (!targetLocations.TryGetValue(
                    requested.StorageLocationId,
                    out var location))
            {
                throw new KeyNotFoundException(
                    $"Storage location '{requested.StorageLocationId}' " +
                    "was not found.");
            }

            if (!location.IsActive)
            {
                throw new InvalidOperationException(
                    $"Storage location '{location.Code}' is inactive and " +
                    "cannot receive returned stock.");
            }
        }

        var returnDocument = new RequisitionIssuanceReturn(
            referenceNumber,
            issuance.RequisitionId,
            issuance.Id,
            request.RequestId,
            returnedByEmployeeId,
            request.Remarks);

        foreach (var (requested, _) in lines)
        {
            returnDocument.AddItem(new RequisitionIssuanceReturnItem(
                returnDocument.Id,
                requested.IssuanceItemId,
                requested.StorageLocationId,
                requested.QuantityReturned));
        }

        await _returnRepository.AddAsync(
            returnDocument,
            cancellationToken);

        // Every return line produces exactly one stock receipt (a
        // StockIn transaction) at the target storage location, with
        // its own unique movement reference.
        var stockLines = new List<RequisitionIssuanceStockLine>();

        var index = 0;

        foreach (var returnItem in returnDocument.Items)
        {
            index++;

            var issuanceItem = issuanceItems[returnItem.IssuanceItemId];

            stockLines.Add(new RequisitionIssuanceStockLine(
                issuanceItem.InventoryItemId,
                returnItem.StorageLocationId,
                returnItem.QuantityReturned,
                $"{returnDocument.ReferenceNumber}-{index}",
                $"Return {returnDocument.ReferenceNumber} against " +
                $"issuance {issuance.IssuanceNumber}"));
        }

        await _inventoryService.ReturnStockAtLocationAsync(
            stockLines,
            cancellationToken);

        // Persist the return document and its items. The stock
        // receipts were already persisted by the Inventory module.
        await _returnRepository.SaveChangesAsync(cancellationToken);

        return returnDocument;
    }

    private static void ValidateRequestShape(
        CreateRequisitionIssuanceReturnRequest request)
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
                "At least one return item is required.",
                nameof(request.Items));
        }

        if (request.Items.Any(item =>
                item.IssuanceItemId == Guid.Empty))
        {
            throw new ArgumentException(
                "Every return item must reference an issuance item.",
                nameof(request.Items));
        }

        if (request.Items.Any(item =>
                item.StorageLocationId == Guid.Empty))
        {
            throw new ArgumentException(
                "Every return item must reference a storage location.",
                nameof(request.Items));
        }

        if (request.Items.Any(item =>
                item.QuantityReturned <= 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "Every returned quantity must be greater than zero.");
        }

        if (request.Items
                .Select(item => item.IssuanceItemId)
                .Distinct()
                .Count() != request.Items.Count)
        {
            throw new InvalidOperationException(
                "An issuance item cannot appear more than once in a " +
                "return document.");
        }
    }

    /// <summary>
    /// A request idempotency identifier may only replay the payload it
    /// was originally used for.
    /// </summary>
    private static void EnsureReturnReplayMatchesRequest(
        RequisitionIssuanceReturn existing,
        CreateRequisitionIssuanceReturnRequest request)
    {
        var existingLines = existing.Items
            .Select(item => (
                item.IssuanceItemId,
                item.StorageLocationId,
                item.QuantityReturned))
            .OrderBy(line => line.IssuanceItemId)
            .ThenBy(line => line.StorageLocationId)
            .ThenBy(line => line.QuantityReturned)
            .ToArray();

        var requestedLines = request.Items
            .Select(item => (
                item.IssuanceItemId,
                item.StorageLocationId,
                item.QuantityReturned))
            .OrderBy(line => line.IssuanceItemId)
            .ThenBy(line => line.StorageLocationId)
            .ThenBy(line => line.QuantityReturned)
            .ToArray();

        if (!existingLines.SequenceEqual(requestedLines))
        {
            throw new InvalidOperationException(
                "The request idempotency identifier was already used " +
                "for a different return payload. Use a new request " +
                "identifier for a new return.");
        }
    }

    private static void EnsureIssuanceIsIssued(
        RequisitionIssuance issuance)
    {
        if (issuance.Status != RequisitionIssuanceStatus.Issued)
        {
            throw new InvalidOperationException(
                $"Issuance '{issuance.IssuanceNumber}' is not issued " +
                "and cannot be returned against.");
        }
    }

    private static RequisitionIssuanceReturnResponse MapResponse(
        RequisitionIssuanceReturn returnDocument)
    {
        return new RequisitionIssuanceReturnResponse(
            returnDocument.Id,
            returnDocument.ReferenceNumber,
            returnDocument.RequisitionId,
            returnDocument.IssuanceDocumentId,
            returnDocument.ReturnedByEmployeeId,
            returnDocument.ReturnedAtUtc,
            returnDocument.Remarks,
            returnDocument.CreatedAtUtc,
            returnDocument.Items
                .Select(item => new RequisitionIssuanceReturnItemResponse(
                    item.Id,
                    item.IssuanceItemId,
                    item.StorageLocationId,
                    item.QuantityReturned))
                .ToArray());
    }
}
