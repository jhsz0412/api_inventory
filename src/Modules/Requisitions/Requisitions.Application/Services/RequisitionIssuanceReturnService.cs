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
    private readonly IProcessingDepartmentDirectory _processingDepartmentDirectory;
    private readonly IDeliveryReturnScope _deliveryReturnScope;
    private readonly IAccessContextProvider _accessContextProvider;
    private readonly IRequisitionFulfillmentNotificationSink? _notificationSink;

    public RequisitionIssuanceReturnService(
        IRequisitionIssuanceRepository issuanceRepository,
        IRequisitionIssuanceReturnRepository returnRepository,
        IRequisitionIssuanceCorrectionRepository correctionRepository,
        IRequisitionReturnNumberSequenceRepository returnSequenceRepository,
        IRequisitionIssuanceInventoryService inventoryService,
        IRequisitionIssuanceUnitOfWork unitOfWork,
        IProcessingDepartmentDirectory processingDepartmentDirectory,
        IDeliveryReturnScope deliveryReturnScope,
        IAccessContextProvider accessContextProvider,
        IRequisitionFulfillmentNotificationSink? notificationSink = null)
    {
        _issuanceRepository = issuanceRepository;
        _returnRepository = returnRepository;
        _correctionRepository = correctionRepository;
        _returnSequenceRepository = returnSequenceRepository;
        _inventoryService = inventoryService;
        _unitOfWork = unitOfWork;
        _processingDepartmentDirectory = processingDepartmentDirectory;
        _deliveryReturnScope = deliveryReturnScope;
        _accessContextProvider = accessContextProvider;
        _notificationSink = notificationSink;
    }

    public Task<RequisitionIssuanceReturnResponse> CreateAsync(
        Guid issuanceId,
        CreateRequisitionIssuanceReturnRequest request,
        CancellationToken cancellationToken = default) =>
        CreateCoreAsync(issuanceId, request, fromDelivery: false, cancellationToken);

    public Task<RequisitionIssuanceReturnResponse> CreateForDeliveryAsync(
        Guid issuanceId, CreateRequisitionIssuanceReturnRequest request, CancellationToken cancellationToken = default) =>
        CreateCoreAsync(issuanceId, request, fromDelivery: true, cancellationToken);

    private async Task<RequisitionIssuanceReturnResponse> CreateCoreAsync(
        Guid issuanceId, CreateRequisitionIssuanceReturnRequest request, bool fromDelivery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var access = await GetAuthorizedEmployeeAsync("requisitions.returns.create", cancellationToken);
        if (access is null || (fromDelivery &&
            (!access.HasPermission("fulfillment.receive") || !access.HasPermission("fulfillment.read"))))
        {
            throw new UnauthorizedAccessException("Processing Department or global access and return permissions are required.");
        }

        if (issuanceId == Guid.Empty)
        {
            throw new ArgumentException(
                "Issuance ID is required.",
                nameof(issuanceId));
        }

        ValidateRequestShape(request);

        var issuance = await _issuanceRepository.GetByIdAsync(
            issuanceId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Issuance '{issuanceId}' was not found.");

        await EnsureReturnEntryPointAsync(issuanceId, fromDelivery, cancellationToken);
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

        // Standalone returns reserve a number independently. Delivery returns
        // share the receiving transaction, including number allocation.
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
                access.EmployeeId,
                referenceNumber,
                fromDelivery,
                token),
            cancellationToken);

        // The return and its stock receipts are committed. The requester and
        // the employee responsible for the original issuance are told.
        await NotifyReturnedAsync(
            returnDocument,
            issuance,
            access.EmployeeId,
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
            await GetAuthorizedEmployeeAsync("requisitions.returns.read", cancellationToken) is null)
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
            await GetAuthorizedEmployeeAsync("requisitions.returns.read", cancellationToken) is null)
        {
            return null;
        }

        return MapResponse(returnDocument);
    }

    private async Task<AccessContext?> GetAuthorizedEmployeeAsync(string permission, CancellationToken cancellationToken)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);
        if (access is null || !access.HasPermission(permission))
            return null;

        if (access.HasGlobalAccess)
            return access;

        return access.DepartmentId is Guid departmentId &&
            departmentId == await _processingDepartmentDirectory.GetProcessingDepartmentIdAsync(cancellationToken)
                ? access : null;
    }

    private async Task EnsureReturnEntryPointAsync(Guid issuanceId, bool fromDelivery, CancellationToken token)
    {
        if (fromDelivery != await _deliveryReturnScope.HasDeliveryAsync(issuanceId, token))
            throw new InvalidOperationException("Returns linked to a delivery must be processed in Receiving & Exceptions.");
    }

    private async Task<RequisitionIssuanceReturn> CreateReturnAsync(
        RequisitionIssuance issuance,
        CreateRequisitionIssuanceReturnRequest request,
        Guid returnedByEmployeeId,
        string referenceNumber,
        bool fromDelivery,
        CancellationToken cancellationToken)
    {
        // The lock is transaction-scoped and serializes returns for
        // this requisition. Concurrent requests therefore see the
        // quantities committed by the request that ran before them.
        await _issuanceRepository.AcquireIssuanceLockAsync(
            issuance.RequisitionId,
            cancellationToken);

        await EnsureReturnEntryPointAsync(issuance.Id, fromDelivery, cancellationToken);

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

    private async Task NotifyReturnedAsync(
        RequisitionIssuanceReturn returnDocument,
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
                    RequisitionFulfillmentNotificationKind.IssuanceReturned,
                    returnDocument.RequisitionId,
                    returnDocument.Id,
                    returnDocument.ReferenceNumber,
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
            // Intentionally ignored: the return is already committed.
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
