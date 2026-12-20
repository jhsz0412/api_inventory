using BuildingBlocks.Application.Security;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace Requisitions.Application.Services;

public sealed class RequisitionService : IRequisitionService
{
    private const string ApprovedPpmpStatus = "Approved";

    private readonly IRequisitionRepository _repository;
    private readonly IRequisitionInventoryService _inventoryService;
    private readonly IRequisitionPpmpService _ppmpService;
    private readonly IRequisitionOrganizationDirectory _organizationDirectory;
    private readonly IRequisitionApprovalSummaryProvider _approvalSummaryProvider;
    private readonly IAccessContextProvider _accessContextProvider;

    public RequisitionService(
        IRequisitionRepository repository,
        IRequisitionInventoryService inventoryService,
        IRequisitionPpmpService ppmpService,
        IRequisitionOrganizationDirectory organizationDirectory,
        IRequisitionApprovalSummaryProvider approvalSummaryProvider,
        IAccessContextProvider accessContextProvider)
    {
        _repository = repository;
        _inventoryService = inventoryService;
        _ppmpService = ppmpService;
        _organizationDirectory = organizationDirectory;
        _approvalSummaryProvider = approvalSummaryProvider;
        _accessContextProvider = accessContextProvider;
    }

    public async Task<RequisitionResponse> CreateAsync(
        CreateRequisitionRequest request,
        Guid requestedByEmployeeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (requestedByEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "The authenticated employee is required to create a requisition.",
                nameof(requestedByEmployeeId));

        var access = await _accessContextProvider.GetAsync(cancellationToken);

        // A requisition belongs to a department. Creating one is a
        // department-scoped write, so a missing context or a missing
        // department must deny the request. The client-supplied department is
        // accepted only when it matches the caller's own department.
        if (access?.DepartmentId is null)
        {
            throw new UnauthorizedAccessException(
                "You do not have department-scoped access to create a requisition.");
        }

        if (request.DepartmentId != access.DepartmentId.Value)
        {
            throw new UnauthorizedAccessException(
                "A requisition can only be created for your own department.");
        }

        var isFiscalYearOpen = await _ppmpService.IsFiscalYearOpenAsync(
            request.FiscalYearId,
            cancellationToken);

        if (isFiscalYearOpen is null)
            throw new KeyNotFoundException(
                $"Fiscal year '{request.FiscalYearId}' was not found.");

        if (!isFiscalYearOpen.Value)
            throw new InvalidOperationException(
                "Requisitions cannot be created for a closed fiscal year.");

        await ValidateReceivedByEmployeeAsync(
            request.ReceivedByEmployeeId,
            request.DepartmentId,
            cancellationToken);

        var requisition = new Requisition(
            requestedByEmployeeId,
            request.DepartmentId,
            request.FiscalYearId,
            request.Purpose,
            request.ReceivedByEmployeeId);

        // The number is assigned during creation, including for drafts. The
        // month is taken from UTC, matching the RequestedAtUtc convention used
        // by the rest of the module.
        var now = DateTime.UtcNow;
        var sequence = await _repository.GetNextMonthlySequenceAsync(
            now.Year,
            now.Month,
            cancellationToken);

        var requisitionNumber = RequisitionNumberSequence.FormatNumber(
            now.Year,
            now.Month,
            sequence);

        requisition.AssignRequisitionNumber(requisitionNumber);

        await _repository.AddAsync(requisition, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        return await MapToResponseAsync(requisition, cancellationToken);
    }

    public async Task<RequisitionResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var requisition = await GetVisibleRequisitionAsync(
            id,
            cancellationToken);

        return requisition is null
            ? null
            : await MapToResponseAsync(requisition, cancellationToken);
    }

    public async Task<RequisitionResponse?> GetByIdForIntegrationAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        // Trusted cross-module integration read (approval inbox and approval
        // coordinator). The caller's own authorization model decides access,
        // for example the approver assigned to the workflow step. Requisition
        // HTTP endpoints must keep using the department-scoped GetByIdAsync.
        var requisition = await _repository.GetByIdAsync(
            id,
            cancellationToken);

        return requisition is null
            ? null
            : await MapToResponseAsync(requisition, cancellationToken);
    }

    public async Task<bool> IsWritableByCurrentUserAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        if (requisitionId == Guid.Empty)
            return false;

        return await GetWritableRequisitionAsync(
            requisitionId,
            cancellationToken) is not null;
    }

    public async Task<IReadOnlyCollection<RequisitionResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        // A missing access context means the request must not see any
        // department-scoped data. It never means "see everything".
        if (access is null)
            return [];

        IReadOnlyCollection<Requisition> requisitions;

        if (access.HasGlobalAccess)
        {
            requisitions = await _repository.GetAllAsync(cancellationToken);
        }
        else
        {
            if (access.DepartmentId is null)
                return [];

            requisitions = await _repository.GetAllInDepartmentAsync(
                access.DepartmentId.Value,
                cancellationToken);
        }

        if (requisitions.Count == 0)
            return [];

        var lookups = await LoadLookupsAsync(
            requisitions,
            cancellationToken);

        return requisitions
            .Select(requisition => MapToResponse(requisition, lookups))
            .ToArray();
    }

    public async Task<IReadOnlyCollection<RequisitionResponse>>
        GetAllForIntegrationAsync(
            CancellationToken cancellationToken = default)
    {
        // Trusted cross-module read for the centralized fulfillment queue.
        // The queue service applies processing-department authorization before
        // it exposes any requisition data.
        var requisitions = await _repository.GetAllAsync(cancellationToken);

        if (requisitions.Count == 0)
            return [];

        var lookups = await LoadLookupsAsync(
            requisitions,
            cancellationToken);

        return requisitions
            .Select(requisition => MapToResponse(requisition, lookups))
            .ToArray();
    }

    public async Task<RequisitionResponse?> ChangeReceivedByAsync(
        Guid requisitionId,
        UpdateRequisitionReceivedByRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var requisition = await GetWritableRequisitionAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        await ValidateReceivedByEmployeeAsync(
            request.ReceivedByEmployeeId,
            requisition.DepartmentId,
            cancellationToken);

        requisition.ChangeReceivedBy(request.ReceivedByEmployeeId);

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapToResponseAsync(requisition, cancellationToken);
    }

    public async Task<RequisitionResponse?> AddItemAsync(
        Guid requisitionId,
        AddRequisitionItemRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        ValidatePpmpItemRequest(
            request.PPMPItemId,
            request.InventoryItemId,
            request.QuantityRequested);

        // Reject an unauthorized or missing requisition before acquiring the
        // PPMP allocation lock. The lock is a SQL Server transaction, so this
        // also keeps denial cheap and side-effect free.
        if (await GetWritableRequisitionAsync(
                requisitionId,
                cancellationToken) is null)
        {
            return null;
        }

        return await _repository.ExecuteWithPpmpAllocationLocksAsync(
            [request.PPMPItemId],
            async lockedCancellationToken =>
            {
                var requisition = await GetWritableRequisitionAsync(
                    requisitionId,
                    lockedCancellationToken);

                if (requisition is null)
                    return null;

                if (requisition.Status is not (RequisitionStatus.Draft or RequisitionStatus.Returned))
                    throw new InvalidOperationException(
                        "Items can only be added to draft requisitions.");

                                var item = await CreateApprovedItemAsync(
                    requisition,
                    request,
                    lockedCancellationToken);

                requisition.AddItem(item);
                await _repository.AddItemAsync(item, lockedCancellationToken);
                await _repository.SaveChangesAsync(lockedCancellationToken);

                return await MapToResponseAsync(
                    requisition,
                    lockedCancellationToken);
            },
            cancellationToken);
    }

    public async Task<RequisitionResponse?> AddItemsAsync(
        Guid requisitionId,
        AddRequisitionItemsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Items is null || request.Items.Count == 0)
            throw new ArgumentException(
                "At least one requisition item is required.",
                nameof(request));

        var items = request.Items.ToArray();

        if (items.Any(item => item is null))
            throw new ArgumentException(
                "Each requisition item must be provided.",
                nameof(request));

        foreach (var item in items)
        {
            ValidatePpmpItemRequest(
                item.PPMPItemId,
                item.InventoryItemId,
                item.QuantityRequested);
        }

        if (items.Select(item => item.PPMPItemId).Distinct().Count() != items.Length)
            throw new ArgumentException(
                "Each PPMP item can only be added once per request.",
                nameof(request));

        if (items.Select(item => item.InventoryItemId).Distinct().Count() != items.Length)
            throw new ArgumentException(
                "Each inventory item can only be added once per request.",
                nameof(request));

        // Reject an unauthorized or missing requisition before acquiring the
        // PPMP allocation locks. The whole batch then runs inside one
        // serializable transaction with an application lock per PPMP item, so
        // either every item is saved or none is.
        if (await GetWritableRequisitionAsync(
                requisitionId,
                cancellationToken) is null)
        {
            return null;
        }

        var ppmpItemIds = items
            .Select(item => item.PPMPItemId)
            .Distinct()
            .ToArray();

        return await _repository.ExecuteWithPpmpAllocationLocksAsync(
            ppmpItemIds,
            async lockedCancellationToken =>
            {
                var requisition = await GetWritableRequisitionAsync(
                    requisitionId,
                    lockedCancellationToken);

                if (requisition is null)
                    return null;

                if (requisition.Status is not (RequisitionStatus.Draft or RequisitionStatus.Returned))
                    throw new InvalidOperationException(
                        "Items can only be added to draft requisitions.");

                // Validate and build every line before changing the
                // requisition, so a rejected line never leaves partial items.
                var newItems = new List<RequisitionItem>(items.Length);

                foreach (var itemRequest in items)
                {
                    newItems.Add(await CreateApprovedItemAsync(
                        requisition,
                        itemRequest,
                        lockedCancellationToken));
                }

                foreach (var item in newItems)
                {
                    requisition.AddItem(item);
                    await _repository.AddItemAsync(
                        item,
                        lockedCancellationToken);
                }

                await _repository.SaveChangesAsync(lockedCancellationToken);

                return await MapToResponseAsync(
                    requisition,
                    lockedCancellationToken);
            },
            cancellationToken);
    }


    public async Task<RequisitionResponse?> UpdateItemAsync(
        Guid requisitionId,
        Guid requisitionItemId,
        UpdateRequisitionItemRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.QuantityRequested <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(request.QuantityRequested),
                "Requested quantity must be greater than zero.");

        var requisition = await GetWritableRequisitionAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        if (requisition.Status is not (RequisitionStatus.Draft or RequisitionStatus.Returned))
            throw new InvalidOperationException(
                "Items can only be updated in draft requisitions.");

        var existingItem = requisition.Items.FirstOrDefault(
            item => item.Id == requisitionItemId);

        if (existingItem is null)
            throw new KeyNotFoundException(
                "The requisition item was not found.");

        return await _repository.ExecuteWithPpmpAllocationLocksAsync(
            [existingItem.PPMPItemId],
            async lockedCancellationToken =>
            {
                var trackedRequisition = await GetWritableRequisitionAsync(
                    requisitionId,
                    lockedCancellationToken);

                if (trackedRequisition is null)
                    return null;

                if (trackedRequisition.Status is not (RequisitionStatus.Draft or RequisitionStatus.Returned))
                    throw new InvalidOperationException(
                        "Items can only be updated in draft requisitions.");

                var item = trackedRequisition.Items.FirstOrDefault(
                    existing => existing.Id == requisitionItemId);

                if (item is null)
                    throw new KeyNotFoundException(
                        "The requisition item was not found.");

                var ppmpItem = await GetApprovedPpmpItemAsync(
                    trackedRequisition,
                    item.PPMPItemId,
                    item.InventoryItemId,
                    lockedCancellationToken);

                EnsureAllocationAvailable(
                    ppmpItem,
                    request.QuantityRequested,
                    ppmpItem.EstimatedUnitCost);

                item.ChangeAmounts(
                    request.QuantityRequested,
                    ppmpItem.EstimatedUnitCost);
                item.UpdateNotes(request.Notes);

                await _repository.SaveChangesAsync(lockedCancellationToken);

                return await MapToResponseAsync(
                    trackedRequisition,
                    lockedCancellationToken);
            },
            cancellationToken);
    }

    public async Task<RequisitionResponse?> RemoveItemAsync(
        Guid requisitionId,
        Guid requisitionItemId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await GetWritableRequisitionAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        if (requisition.Status is not (RequisitionStatus.Draft or RequisitionStatus.Returned))
            throw new InvalidOperationException(
                "Items can only be removed from draft requisitions.");

        requisition.RemoveItem(requisitionItemId);

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapToResponseAsync(requisition, cancellationToken);
    }

    public async Task<RequisitionResponse?> SubmitAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await GetWritableRequisitionAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        if (requisition.Status is not (RequisitionStatus.Draft or RequisitionStatus.Returned))
            throw new InvalidOperationException(
                "Only draft or returned requisitions can be submitted.");

        var ppmpItemIds = requisition.Items
            .Select(item => item.PPMPItemId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        return await _repository.ExecuteWithPpmpAllocationLocksAsync(
            ppmpItemIds,
            async lockedCancellationToken =>
            {
                var trackedRequisition = await GetWritableRequisitionAsync(
                    requisitionId,
                    lockedCancellationToken);

                if (trackedRequisition is null)
                    return null;

                if (trackedRequisition.Status is not (RequisitionStatus.Draft or RequisitionStatus.Returned))
                    throw new InvalidOperationException(
                        "Only draft or returned requisitions can be submitted.");

                foreach (var item in trackedRequisition.Items)
                {
                    var ppmpItem = await GetApprovedPpmpItemAsync(
                        trackedRequisition,
                        item.PPMPItemId,
                        item.InventoryItemId,
                        lockedCancellationToken);

                    EnsureAllocationAvailable(
                        ppmpItem,
                        item.QuantityRequested,
                        item.EstimatedUnitCost);
                }

                trackedRequisition.Submit();

                await _repository.SaveChangesAsync(lockedCancellationToken);

                return await MapToResponseAsync(
                    trackedRequisition,
                    lockedCancellationToken);
            },
            cancellationToken);
    }

    public async Task<RequisitionResponse?> ApproveAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        // Approval is a trusted approval-workflow transition, not a
        // department-scoped authoring write. It is invoked only by the
        // RequisitionApprovalCoordinator after the Approvals module has
        // verified that the actor is the assigned approver, so an approver may
        // belong to a different department than the requisition.
        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        requisition.Approve();

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapToResponseAsync(requisition, cancellationToken);
    }

    public async Task<RequisitionResponse?> RejectAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        // See ApproveAsync: rejection is authorized by the approval workflow,
        // not by the caller's department.
        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        requisition.Reject();

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapToResponseAsync(requisition, cancellationToken);
    }

    public async Task<RequisitionResponse?> ReturnForRevisionAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await _repository.GetByIdAsync(requisitionId, cancellationToken);
        if (requisition is null)
            return null;

        requisition.ReturnForRevision();
        await _repository.SaveChangesAsync(cancellationToken);
        return await MapToResponseAsync(requisition, cancellationToken);
    }

    public async Task<RequisitionResponse?> CancelAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await GetWritableRequisitionAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        if (requisition.Status != RequisitionStatus.Cancelled)
            requisition.Cancel();

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapToResponseAsync(requisition, cancellationToken);
    }

    public async Task<RequisitionResponse?> FulfillAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await GetWritableRequisitionAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        // The legacy path deducted aggregate stock without identifying the
        // storage location the stock came from, which broke the invariant
        // that the aggregate balance equals the sum of all location
        // balances. Stock now moves only through the location-aware
        // warehouse issuance workflow, so this operation changes no data.
        throw new InvalidOperationException(
            "Direct requisition fulfillment is no longer supported because " +
            "stock must be issued from a specific storage location. Create a " +
            "warehouse issuance for this requisition instead " +
            "(POST /api/requisitions/{id}/issuances).");
    }

    public async Task<RequisitionResponse?> MarkFulfilledAfterDeliveryAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        // This is the trusted Delivery integration that keeps the requisition
        // lifecycle in sync after a delivery is dispatched. It is not a
        // caller-facing operation, so it is deliberately not department-scoped:
        // the delivery workflow may run in a different department's context.
        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        // Recovery is idempotent: already fulfilled means success.
        // Do not save or issue inventory again.
        if (requisition.Status == RequisitionStatus.Fulfilled)
            return await MapToResponseAsync(requisition, cancellationToken);

        if (requisition.Status != RequisitionStatus.Approved &&
            requisition.Status != RequisitionStatus.FulfillmentInProgress)
        {
            throw new InvalidOperationException(
                "Only approved requisitions or requisitions already in progress " +
                "can be fulfilled after delivery.");
        }

        if (requisition.Items.Count == 0)
            throw new InvalidOperationException(
                "A requisition must contain at least one item to be fulfilled.");

        if (requisition.Status == RequisitionStatus.Approved)
            requisition.BeginFulfillment();

        requisition.MarkFulfilled();

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapToResponseAsync(requisition, cancellationToken);
    }

    /// <summary>
    /// Returns a requisition the caller may read. A missing access context or
    /// a missing department denies access instead of widening it. Only
    /// data.global.read allows cross-department reads.
    /// </summary>
    private async Task<Requisition?> GetVisibleRequisitionAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (access is null)
            return null;

        if (access.HasGlobalAccess)
        {
            return await _repository.GetByIdAsync(
                id,
                cancellationToken);
        }

        if (access.DepartmentId is Guid departmentId)
        {
            var requisition = await _repository.GetByIdInDepartmentAsync(
                id,
                departmentId,
                cancellationToken);

            if (requisition is not null)
                return requisition;

            // A cross-department assigned approver may read the specific
            // requisition they are assigned to act on. This is a narrow
            // read-access lookup for a single requisition; it never grants
            // access to requisition lists or other department-owned data.
            if (await _approvalSummaryProvider.IsAssignedApproverAsync(
                    id,
                    access.EmployeeId,
                    cancellationToken))
            {
                return await _repository.GetByIdAsync(
                    id,
                    cancellationToken);
            }

            return null;
        }

        // Missing department: an assigned approver may still read the
        // specific requisition they are assigned to act on.
        if (await _approvalSummaryProvider.IsAssignedApproverAsync(
                id,
                access.EmployeeId,
                cancellationToken))
        {
            return await _repository.GetByIdAsync(
                id,
                cancellationToken);
        }

        return null;
    }

    /// <summary>
    /// Returns a requisition the caller may change through a department-owned
    /// authoring operation (items, submit, cancel, received-by, fulfill).
    /// Authoring writes are always limited to the caller's own department;
    /// data.global.read widens read visibility only and never authorizes these
    /// mutations.
    /// </summary>
    private async Task<Requisition?> GetWritableRequisitionAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (access?.DepartmentId is null)
            return null;

        return await _repository.GetByIdInDepartmentForUpdateAsync(
            id,
            access.DepartmentId.Value,
            cancellationToken);
    }

    private async Task ValidateReceivedByEmployeeAsync(
        Guid? receivedByEmployeeId,
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        if (!receivedByEmployeeId.HasValue)
            return;

        if (receivedByEmployeeId.Value == Guid.Empty)
            throw new ArgumentException(
                "The designated receiving employee cannot be an empty identifier.",
                nameof(receivedByEmployeeId));

        var employees = await _organizationDirectory.GetEmployeesAsync(
            [receivedByEmployeeId.Value],
            cancellationToken);

        if (!employees.TryGetValue(
                receivedByEmployeeId.Value,
                out var employee))
        {
            throw new KeyNotFoundException(
                "The designated receiving employee was not found.");
        }

        if (!employee.IsActive)
            throw new InvalidOperationException(
                "The designated receiving employee is inactive and cannot " +
                "receive a requisition.");

        if (employee.DepartmentId != departmentId)
            throw new InvalidOperationException(
                "The designated receiving employee must belong to the " +
                "requesting department.");
    }

    private async Task<RequisitionResponse> MapToResponseAsync(
        Requisition requisition,
        CancellationToken cancellationToken)
    {
        var lookups = await LoadLookupsAsync(
            [requisition],
            cancellationToken);

        return MapToResponse(requisition, lookups);
    }

    private async Task<RequisitionLookupContext> LoadLookupsAsync(
        IReadOnlyCollection<Requisition> requisitions,
        CancellationToken cancellationToken)
    {
        var requisitionIds = requisitions
            .Select(requisition => requisition.Id)
            .Distinct()
            .ToArray();

        var approvals = await _approvalSummaryProvider.GetSummariesAsync(
            requisitionIds,
            cancellationToken);

        var employeeIds = requisitions
            .Select(requisition => requisition.RequestedByEmployeeId)
            .Concat(requisitions
                .Where(requisition => requisition.ReceivedByEmployeeId.HasValue)
                .Select(requisition => requisition.ReceivedByEmployeeId!.Value))
            .Concat(approvals.Values
                .Where(approval => approval.ApprovedByEmployeeId.HasValue)
                .Select(approval => approval.ApprovedByEmployeeId!.Value))
            .Distinct()
            .ToArray();

        var departmentIds = requisitions
            .Select(requisition => requisition.DepartmentId)
            .Distinct()
            .ToArray();

        var fiscalYearIds = requisitions
            .Select(requisition => requisition.FiscalYearId)
            .Distinct()
            .ToArray();

        var inventoryItemIds = requisitions
            .SelectMany(requisition => requisition.Items)
            .Select(item => item.InventoryItemId)
            .Distinct()
            .ToArray();

        // The employee and department lookups both read the scoped
        // OrganizationDbContext. A DbContext cannot run two queries at the
        // same time, so these two lookups must run one after the other.
        var employees = await _organizationDirectory.GetEmployeesAsync(
            employeeIds,
            cancellationToken);

        var departments = await _organizationDirectory.GetDepartmentsAsync(
            departmentIds,
            cancellationToken);

        // Fiscal years and inventory belong to other modules with their own
        // DbContext instances, so these two lookups can still run together.
        var fiscalYearsTask = _ppmpService.GetFiscalYearsAsync(
            fiscalYearIds,
            cancellationToken);

        var inventoryTask = _inventoryService.GetItemsAsync(
            inventoryItemIds,
            cancellationToken);

        await Task.WhenAll(
            fiscalYearsTask,
            inventoryTask);

        return new RequisitionLookupContext(
            employees,
            departments,
            await fiscalYearsTask,
            approvals,
            await inventoryTask);
    }

    private static RequisitionResponse MapToResponse(
        Requisition requisition,
        RequisitionLookupContext lookups)
    {
        var department = lookups.Departments.GetValueOrDefault(
            requisition.DepartmentId);

        var requestedBy = lookups.Employees.GetValueOrDefault(
            requisition.RequestedByEmployeeId);

        var receivedBy = requisition.ReceivedByEmployeeId.HasValue
            ? lookups.Employees.GetValueOrDefault(
                requisition.ReceivedByEmployeeId.Value)
            : null;

        var fiscalYear = lookups.FiscalYears.GetValueOrDefault(
            requisition.FiscalYearId);

        var approval = lookups.Approvals.GetValueOrDefault(requisition.Id);

        RequisitionEmployeeInfo? approvedBy = null;

        if (approval?.ApprovedByEmployeeId is Guid approvedByEmployeeId)
        {
            approvedBy = lookups.Employees.GetValueOrDefault(
                approvedByEmployeeId);
        }

        return new RequisitionResponse(
            requisition.Id,
            requisition.RequisitionNumber,
            requisition.RequestedByEmployeeId,
            requisition.DepartmentId,
            requisition.FiscalYearId,
            requisition.RequestedAtUtc,
            requisition.Purpose,
            requisition.Status.ToString(),
            requisition.Items
                .Select(item => MapItem(item, lookups))
                .ToArray(),
            requisition.ReceivedByEmployeeId,
            ToParty(requestedBy),
            ToParty(receivedBy),
            department is null
                ? null
                : new RequisitionDepartmentResponse(
                    department.DepartmentId,
                    department.Code,
                    department.Name),
            fiscalYear is null
                ? null
                : new RequisitionFiscalYearResponse(
                    fiscalYear.FiscalYearId,
                    fiscalYear.Code,
                    fiscalYear.Name,
                    fiscalYear.Status),
            department?.Code,
            approval is null
                ? null
                : new RequisitionApprovalInfoResponse(
                    approval.ApprovedByEmployeeId,
                    approval.ApprovedAtUtc,
                    approval.CurrentApproverEmployeeId,
                    approval.IsCompleted,
                    approval.IsRejected,
                    ToParty(approvedBy)),
            // The current approval workflow only designates approvers. There
            // is no deterministic "issued by" assignment, so the field stays
            // null until an explicit workflow designation is introduced.
            IssuedBy: null);
    }

    private static RequisitionItemResponse MapItem(
        RequisitionItem item,
        RequisitionLookupContext lookups)
    {
        var inventoryItem = lookups.InventoryItems.GetValueOrDefault(
            item.InventoryItemId);

        return new RequisitionItemResponse(
            item.Id,
            item.PPMPItemId,
            item.InventoryItemId,
            item.QuantityRequested,
            item.FulfilledQuantity,
            item.EstimatedUnitCost,
            item.Notes,
            inventoryItem?.StockNumber,
            inventoryItem?.Name,
            inventoryItem?.UnitOfMeasure,
            inventoryItem?.UnitOfMeasureCode,
            item.QuantityRequested - item.FulfilledQuantity);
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

    private sealed record RequisitionLookupContext(
        IReadOnlyDictionary<Guid, RequisitionEmployeeInfo> Employees,
        IReadOnlyDictionary<Guid, RequisitionDepartmentInfo> Departments,
        IReadOnlyDictionary<Guid, RequisitionFiscalYearInfo> FiscalYears,
        IReadOnlyDictionary<Guid, RequisitionApprovalSummary> Approvals,
        IReadOnlyDictionary<Guid, RequisitionInventoryItem> InventoryItems);

    private async Task<RequisitionItem> CreateApprovedItemAsync(
        Requisition requisition,
        AddRequisitionItemRequest request,
        CancellationToken cancellationToken)
    {
        var inventoryItem = await _inventoryService.GetItemAsync(
            request.InventoryItemId,
            cancellationToken);

        if (inventoryItem is null)
            throw new KeyNotFoundException(
                $"Inventory item '{request.InventoryItemId}' was not found.");

        if (!inventoryItem.IsActive)
            throw new InvalidOperationException(
                $"Inventory item '{inventoryItem.ItemCode}' is inactive " +
                "and cannot be added to a requisition.");

        var ppmpItem = await GetApprovedPpmpItemAsync(
            requisition,
            request.PPMPItemId,
            request.InventoryItemId,
            cancellationToken);

        EnsureAllocationAvailable(
            ppmpItem,
            request.QuantityRequested,
            ppmpItem.EstimatedUnitCost);

        return new RequisitionItem(
            requisition.Id,
            request.PPMPItemId,
            request.InventoryItemId,
            request.QuantityRequested,
            ppmpItem.EstimatedUnitCost,
            request.Notes);
    }

    private async Task<RequisitionPpmpItem> GetApprovedPpmpItemAsync(
        Requisition requisition,
        Guid ppmpItemId,
        Guid inventoryItemId,
        CancellationToken cancellationToken)
    {
        var ppmpItem = await _ppmpService.GetPpmpItemAsync(
            ppmpItemId,
            cancellationToken);

        if (ppmpItem is null)
            throw new KeyNotFoundException(
                $"PPMP item '{ppmpItemId}' was not found.");

        if (!string.Equals(
                ppmpItem.PPMPStatus,
                ApprovedPpmpStatus,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"PPMP item '{ppmpItemId}' is not part of an approved PPMP. " +
                $"Current PPMP status: '{ppmpItem.PPMPStatus}'.");
        }

        if (!ppmpItem.FiscalYearIsOpen)
            throw new InvalidOperationException(
                "The fiscal year is closed. Requisition activity is not allowed.");

        if (ppmpItem.FiscalYearId != requisition.FiscalYearId)
            throw new InvalidOperationException(
                "The PPMP item does not belong to the requisition's fiscal year.");

        if (ppmpItem.DepartmentId != requisition.DepartmentId)
            throw new InvalidOperationException(
                "The PPMP item does not belong to the requisition's department.");

        if (ppmpItem.InventoryItemId != inventoryItemId)
            throw new InvalidOperationException(
                "The PPMP item does not match the selected inventory item.");

        return ppmpItem;
    }

    private static void EnsureAllocationAvailable(
        RequisitionPpmpItem ppmpItem,
        decimal requestedQuantity,
        decimal unitCost)
    {
        var committedQuantity = decimal.Round(
            ppmpItem.ReservedQuantity + ppmpItem.FulfilledQuantity,
            4,
            MidpointRounding.AwayFromZero);

        var remainingQuantity = ppmpItem.ApprovedQuantity - committedQuantity;

        if (requestedQuantity > remainingQuantity)
            throw new InvalidOperationException(
                $"Insufficient PPMP allocation for inventory item " +
                $"'{ppmpItem.InventoryItemId}'. Requested: {requestedQuantity}, " +
                $"Remaining: {Math.Max(0m, remainingQuantity)}.");

        var committedBudget = decimal.Round(
            ppmpItem.ReservedBudget + ppmpItem.FulfilledBudget,
            4,
            MidpointRounding.AwayFromZero);

        var remainingBudget = ppmpItem.ApprovedBudget - committedBudget;
        var requestedBudget = decimal.Round(
            requestedQuantity * unitCost,
            4,
            MidpointRounding.AwayFromZero);

        if (requestedBudget > remainingBudget)
            throw new InvalidOperationException(
                $"Insufficient PPMP budget for inventory item " +
                $"'{ppmpItem.InventoryItemId}'. Requested: {requestedBudget:0.0000}, " +
                $"Remaining: {Math.Max(0m, remainingBudget):0.0000}.");
    }

    private static void ValidatePpmpItemRequest(
        Guid ppmpItemId,
        Guid inventoryItemId,
        decimal quantityRequested)
    {
        if (ppmpItemId == Guid.Empty)
            throw new ArgumentException(
                "A PPMP item is required for every requisition item.",
                nameof(ppmpItemId));

        if (inventoryItemId == Guid.Empty)
            throw new ArgumentException(
                "Inventory item is required.",
                nameof(inventoryItemId));

        if (quantityRequested <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(quantityRequested),
                "Requested quantity must be greater than zero.");
    }
}
