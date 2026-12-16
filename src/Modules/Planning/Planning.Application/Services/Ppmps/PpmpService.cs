using BuildingBlocks.Application.Security;
using Planning.Application.Contracts;
using Planning.Application.DTOs.Ppmps;
using Planning.Domain.Entities;
using Planning.Domain.Enums;

namespace Planning.Application.Services.Ppmps;

public sealed class PpmpService(
    IPpmpRepository repository,
    IFiscalYearRepository fiscalYearRepository,
    IPlanningDepartmentLookup departmentLookup,
    IPlanningInventoryLookup inventoryLookup,
    IPlanningEmployeeLookup employeeLookup,
    IPpmpUsageProvider usageProvider,
    IPpmpApprovalAccessProvider approvalAccessProvider,
    IAccessContextProvider accessContextProvider) : IPpmpService
{
    public async Task<PpmpResponse> CreateAsync(
        CreatePpmpRequest request,
        Guid? actorEmployeeId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var access = await accessContextProvider.GetAsync(cancellationToken);

        // A PPMP belongs to a department. Creating one is a department-scoped
        // write, so a missing context or a missing department must deny the
        // request. data.global.read widens read visibility only and never
        // grants the right to create PPMPs for another department.
        if (access?.DepartmentId is null)
        {
            throw new UnauthorizedAccessException(
                "You do not have department-scoped access to create a PPMP.");
        }

        if (request.DepartmentId != access.DepartmentId.Value)
        {
            throw new UnauthorizedAccessException(
                "A PPMP can only be created for your own department.");
        }

        var fiscalYear = await fiscalYearRepository.GetByIdAsync(
            request.FiscalYearId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Fiscal year '{request.FiscalYearId}' was not found.");

        if (fiscalYear.Status == FiscalYearStatus.Closed)
            throw new InvalidOperationException(
                "A PPMP cannot be created for a closed fiscal year.");

        var department = await departmentLookup.GetByIdAsync(
            request.DepartmentId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Department '{request.DepartmentId}' was not found.");

        if (!department.IsActive)
            throw new InvalidOperationException(
                "A PPMP cannot be created for an inactive department.");

        if (await repository.ExistsForDepartmentAsync(
                request.FiscalYearId,
                request.DepartmentId,
                cancellationToken: cancellationToken))
        {
            throw new InvalidOperationException(
                "This department already has a PPMP for the fiscal year.");
        }

        var code = NormalizeCode(request.Code);

        if (await repository.ExistsByCodeAsync(
                request.FiscalYearId, code,
                cancellationToken: cancellationToken))
        {
            throw new InvalidOperationException(
                $"A PPMP with reference number '{code}' already exists " +
                "for this fiscal year.");
        }

        var ppmp = new Ppmp(
            request.FiscalYearId,
            request.DepartmentId,
            code,
            request.Description,
            actorEmployeeId);

        ppmp.AddHistory(
            PpmpApprovalAction.Created,
            null,
            ppmp.Status.ToString(),
            actorEmployeeId);

        await repository.AddAsync(ppmp, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<IReadOnlyList<PpmpResponse>> GetAllAsync(
        PpmpFilterRequest filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var status = ParseStatus(filter.Status);

        var access = await accessContextProvider.GetAsync(cancellationToken);

        // A missing access context means the request must not see any
        // department-scoped data. It never means "see everything".
        if (access is null)
            return [];

        var departmentId = filter.DepartmentId;

        if (!access.HasGlobalAccess)
        {
            if (access.DepartmentId is null)
                return [];

            if (departmentId.HasValue &&
                departmentId.Value != access.DepartmentId.Value)
            {
                return [];
            }

            departmentId = access.DepartmentId.Value;
        }

        var ppmps = await repository.GetAllAsync(
            new PpmpFilter(filter.FiscalYearId, departmentId, status),
            cancellationToken);

        var responses = new List<PpmpResponse>(ppmps.Count);

        foreach (var ppmp in ppmps)
            responses.Add(await MapToResponseAsync(ppmp, cancellationToken));

        return responses;
    }

    public async Task<PpmpResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var ppmp = await GetVisiblePpmpAsync(id, cancellationToken);
        return ppmp is null
            ? null
            : await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<PpmpResponse?> GetByIdForIntegrationAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        // Trusted cross-module integration read (approval coordinator). The
        // coordinator applies the approval authorization rules, which include
        // an approver from another department. PPMP HTTP endpoints must keep
        // using the department-scoped GetByIdAsync.
        var ppmp = await repository.GetByIdAsync(id, cancellationToken);

        return ppmp is null
            ? null
            : await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<bool> IsWritableByCurrentUserAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default)
    {
        if (ppmpId == Guid.Empty)
            return false;

        return await GetWritablePpmpAsync(ppmpId, cancellationToken) is not null;
    }

    public async Task<PpmpResponse?> UpdateAsync(
        Guid id,
        UpdatePpmpRequest request,
        Guid? actorEmployeeId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ppmp = await GetWritablePpmpAsync(id, cancellationToken);
        if (ppmp is null)
            return null;

        var code = NormalizeCode(request.Code);

        if (await repository.ExistsByCodeAsync(
                ppmp.FiscalYearId, code, id,
                cancellationToken))
        {
            throw new InvalidOperationException(
                $"A PPMP with reference number '{code}' already exists " +
                "for this fiscal year.");
        }

        var previous = ppmp.Status.ToString();
        ppmp.UpdateDetails(code, request.Description);

        var history = ppmp.AddHistory(
            PpmpApprovalAction.Updated,
            previous,
            ppmp.Status.ToString(),
            actorEmployeeId);

        await repository.AddHistoryAsync(history, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<PpmpResponse?> SubmitAsync(
        Guid id,
        Guid? actorEmployeeId = null,
        string? comments = null,
        CancellationToken cancellationToken = default)
    {
        var ppmp = await GetWritablePpmpAsync(id, cancellationToken);
        if (ppmp is null)
            return null;

        await EnsureFiscalYearOpenAsync(
            ppmp.FiscalYearId, cancellationToken);

        var history = ppmp.Submit(actorEmployeeId, comments);

        await repository.AddHistoryAsync(history, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<PpmpResponse?> ApproveAsync(
        Guid id,
        Guid? actorEmployeeId = null,
        string? comments = null,
        CancellationToken cancellationToken = default)
    {
        var ppmp = await GetWritablePpmpAsync(id, cancellationToken);
        if (ppmp is null)
            return null;

        await EnsureFiscalYearOpenAsync(
            ppmp.FiscalYearId, cancellationToken);

        var usage = await usageProvider.GetUsageAsync(
            ppmp.Items.Select(item => item.Id).ToArray(),
            cancellationToken);

        foreach (var item in ppmp.Items)
        {
            usage.TryGetValue(item.Id, out var committed);

            var committedQuantity =
                (committed?.ReservedQuantity ?? 0m) +
                (committed?.FulfilledQuantity ?? 0m);

            if (item.PlannedQuantity < committedQuantity)
                throw new InvalidOperationException(
                    $"PPMP item '{item.Id}' cannot be approved because " +
                    $"{committedQuantity} units are already committed by " +
                    "requisitions.");

            var committedBudget =
                (committed?.ReservedBudget ?? 0m) +
                (committed?.FulfilledBudget ?? 0m);

            if (item.EstimatedTotalCost < committedBudget)
                throw new InvalidOperationException(
                    $"PPMP item '{item.Id}' cannot be approved because " +
                    $"the planned budget is lower than the committed amount " +
                    $"of {committedBudget:0.00}.");
        }

        var history = ppmp.Approve(actorEmployeeId, comments);

        await repository.AddHistoryAsync(history, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<PpmpResponse?> ReturnForRevisionAsync(
        Guid id,
        Guid? actorEmployeeId = null,
        string? comments = null,
        CancellationToken cancellationToken = default)
    {
        var ppmp = await GetWritablePpmpAsync(id, cancellationToken);
        if (ppmp is null)
            return null;

        var history = ppmp.ReturnForRevision(actorEmployeeId, comments);

        await repository.AddHistoryAsync(history, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<PpmpResponse?> RejectAsync(
        Guid id,
        Guid? actorEmployeeId = null,
        string? comments = null,
        CancellationToken cancellationToken = default)
    {
        var ppmp = await GetWritablePpmpAsync(id, cancellationToken);
        if (ppmp is null)
            return null;

        var history = ppmp.Reject(actorEmployeeId, comments);

        await repository.AddHistoryAsync(history, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<PpmpResponse?> AddItemAsync(
        Guid ppmpId,
        AddPpmpItemRequest request,
        Guid? actorEmployeeId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ppmp = await GetWritablePpmpAsync(ppmpId, cancellationToken);
        if (ppmp is null)
            return null;

        EnsureEditable(ppmp);

        var inventoryItem = await inventoryLookup.GetByIdAsync(
            request.InventoryItemId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Inventory item '{request.InventoryItemId}' was not found.");

        EnsureInventoryItemEligible(inventoryItem);

        var item = new PpmpItem(
            ppmp.Id,
            request.InventoryItemId,
            request.PlannedQuantity,
            request.EstimatedUnitCost);

        ppmp.AddItem(item);

        var history = ppmp.AddHistory(
            PpmpApprovalAction.ItemAdded,
            ppmp.Status.ToString(),
            ppmp.Status.ToString(),
            actorEmployeeId,
            inventoryItem.ItemCode);

        await repository.AddItemAsync(item, cancellationToken);
        await repository.AddHistoryAsync(history, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<PpmpResponse?> UpdateItemAsync(
        Guid ppmpId,
        Guid ppmpItemId,
        UpdatePpmpItemRequest request,
        Guid? actorEmployeeId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ppmp = await GetWritablePpmpAsync(ppmpId, cancellationToken);
        if (ppmp is null)
            return null;

        EnsureEditable(ppmp);

        var existingItem = ppmp.GetItem(ppmpItemId);
        var inventoryItem = await inventoryLookup.GetByIdAsync(
            existingItem.InventoryItemId, cancellationToken);

        ppmp.ReplaceItemAmounts(
            ppmpItemId,
            request.PlannedQuantity,
            request.EstimatedUnitCost);

        var history = ppmp.AddHistory(
            PpmpApprovalAction.ItemUpdated,
            ppmp.Status.ToString(),
            ppmp.Status.ToString(),
            actorEmployeeId,
            inventoryItem?.ItemCode ?? "PPMP item");

        await repository.AddHistoryAsync(history, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<PpmpResponse?> RemoveItemAsync(
        Guid ppmpId,
        Guid ppmpItemId,
        Guid? actorEmployeeId = null,
        CancellationToken cancellationToken = default)
    {
        var ppmp = await GetWritablePpmpAsync(ppmpId, cancellationToken);
        if (ppmp is null)
            return null;

        EnsureEditable(ppmp);

        var existingItem = ppmp.GetItem(ppmpItemId);
        var inventoryItem = await inventoryLookup.GetByIdAsync(
            existingItem.InventoryItemId, cancellationToken);

        ppmp.RemoveItem(ppmpItemId);

        var history = ppmp.AddHistory(
            PpmpApprovalAction.ItemRemoved,
            ppmp.Status.ToString(),
            ppmp.Status.ToString(),
            actorEmployeeId,
            inventoryItem?.ItemCode ?? "PPMP item");

        await repository.AddHistoryAsync(history, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return await MapToResponseAsync(ppmp, cancellationToken);
    }

    public async Task<PpmpUtilizationResponse?> GetUtilizationAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default)
    {
        var ppmp = await GetVisiblePpmpAsync(ppmpId, cancellationToken);
        if (ppmp is null)
            return null;

        return await MapUtilizationAsync(ppmp, cancellationToken);
    }

    public async Task<PpmpItemUtilizationResponse?> GetItemUtilizationAsync(
        Guid ppmpId,
        Guid ppmpItemId,
        CancellationToken cancellationToken = default)
    {
        var ppmp = await GetVisiblePpmpAsync(ppmpId, cancellationToken);
        if (ppmp is null)
            return null;

        var item = ppmp.Items.FirstOrDefault(x => x.Id == ppmpItemId);
        if (item is null)
            return null;

        var utilization = await MapUtilizationAsync(ppmp, cancellationToken);
        return utilization.Items.First(x => x.PpmpItemId == ppmpItemId);
    }

    public async Task<PpmpItemAvailabilityResponse?> GetItemAvailabilityAsync(
        Guid ppmpItemId,
        CancellationToken cancellationToken = default)
    {
        var item = await repository.GetItemByIdAsync(
            ppmpItemId, cancellationToken);

        if (item is null)
            return null;

        // This method backs the Requisitions module contract, not an HTTP
        // endpoint. Its visibility is intentionally not department-scoped:
        // Requisitions validates the PPMP item against the requisition's
        // department before using the snapshot. Keep the contract unchanged.
        var ppmp = await repository.GetByIdAsync(item.PpmpId, cancellationToken);
        if (ppmp is null)
            return null;

        var fiscalYear = await fiscalYearRepository.GetByIdAsync(
            ppmp.FiscalYearId, cancellationToken);

        if (fiscalYear is null)
            return null;

        var usage = await usageProvider.GetUsageAsync(
            [item.Id], cancellationToken);

        usage.TryGetValue(item.Id, out var committed);

        return new PpmpItemAvailabilityResponse(
            item.Id,
            ppmp.Id,
            ppmp.FiscalYearId,
            ppmp.DepartmentId,
            ppmp.Status.ToString(),
            fiscalYear.IsOpen,
            item.InventoryItemId,
            item.ApprovedUnitCost ?? item.EstimatedUnitCost,
            item.ApprovedQuantity ?? 0m,
            committed?.ReservedQuantity ?? 0m,
            committed?.FulfilledQuantity ?? 0m,
            item.ApprovedTotalCost ?? 0m,
            committed?.ReservedBudget ?? 0m,
            committed?.FulfilledBudget ?? 0m);
    }

    public async Task<bool?> IsFiscalYearOpenAsync(
        Guid fiscalYearId,
        CancellationToken cancellationToken = default)
    {
        var fiscalYear = await fiscalYearRepository.GetByIdAsync(
            fiscalYearId, cancellationToken);

        return fiscalYear?.IsOpen;
    }

    private async Task<PpmpUtilizationResponse> MapUtilizationAsync(
        Ppmp ppmp,
        CancellationToken cancellationToken)
    {
        var usage = await usageProvider.GetUsageAsync(
            ppmp.Items.Select(item => item.Id).ToArray(),
            cancellationToken);

        var inventoryItems = await inventoryLookup.GetByIdsAsync(
            ppmp.Items.Select(item => item.InventoryItemId).ToArray(),
            cancellationToken);

        var itemResponses = new List<PpmpItemUtilizationResponse>();

        foreach (var item in ppmp.Items.OrderBy(x => x.InventoryItemId))
        {
            usage.TryGetValue(item.Id, out var committed);

            var approvedQuantity = item.ApprovedQuantity ?? 0m;
            var approvedBudget = item.ApprovedTotalCost ?? 0m;
            var reservedQuantity = committed?.ReservedQuantity ?? 0m;
            var fulfilledQuantity = committed?.FulfilledQuantity ?? 0m;
            var reservedBudget = committed?.ReservedBudget ?? 0m;
            var fulfilledBudget = committed?.FulfilledBudget ?? 0m;

            inventoryItems.TryGetValue(item.InventoryItemId, out var master);

            itemResponses.Add(new PpmpItemUtilizationResponse(
                item.Id,
                item.InventoryItemId,
                master?.ItemCode,
                master?.Name,
                master?.UnitOfMeasureCode,
                approvedQuantity,
                reservedQuantity,
                fulfilledQuantity,
                Math.Max(0m, approvedQuantity - reservedQuantity - fulfilledQuantity),
                item.ApprovedUnitCost ?? item.EstimatedUnitCost,
                approvedBudget,
                reservedBudget,
                fulfilledBudget,
                Math.Max(0m, approvedBudget - reservedBudget - fulfilledBudget)));
        }

        return new PpmpUtilizationResponse(
            ppmp.Id,
            ppmp.FiscalYearId,
            ppmp.DepartmentId,
            ppmp.Code,
            ppmp.Status.ToString(),
            itemResponses.Sum(x => x.ApprovedBudget),
            itemResponses.Sum(x => x.ReservedBudget),
            itemResponses.Sum(x => x.FulfilledBudget),
            itemResponses.Sum(x => x.RemainingBudget),
            itemResponses);
    }

    private async Task<PpmpResponse> MapToResponseAsync(
        Ppmp ppmp,
        CancellationToken cancellationToken)
    {
        var inventoryItems = await inventoryLookup.GetByIdsAsync(
            ppmp.Items.Select(item => item.InventoryItemId).ToArray(),
            cancellationToken);

        var actorEmployees = await employeeLookup.GetByIdsAsync(
            ppmp.ApprovalHistory
                .Where(entry => entry.ActorEmployeeId.HasValue)
                .Select(entry => entry.ActorEmployeeId!.Value)
                .ToArray(),
            cancellationToken);

        var items = ppmp.Items
            .OrderBy(item => item.CreatedAtUtc)
            .Select(item =>
            {
                inventoryItems.TryGetValue(item.InventoryItemId, out var master);

                return new PpmpItemResponse(
                    item.Id,
                    item.PpmpId,
                    item.InventoryItemId,
                    master?.ItemCode,
                    master?.Name,
                    master?.UnitOfMeasureCode,
                    item.PlannedQuantity,
                    item.EstimatedUnitCost,
                    item.EstimatedTotalCost,
                    item.ApprovedQuantity,
                    item.ApprovedUnitCost,
                    item.ApprovedTotalCost,
                    item.CreatedAtUtc,
                    item.UpdatedAtUtc);
            })
            .ToArray();

        var history = ppmp.ApprovalHistory
            .OrderBy(x => x.OccurredAtUtc)
            .ThenBy(x => x.Id)
            .Select(x => new PpmpApprovalHistoryResponse(
                x.Id,
                x.Action.ToString(),
                x.ActorEmployeeId,
                x.ActorEmployeeId is Guid actorId
                    ? actorEmployees.GetValueOrDefault(actorId)?.DisplayName
                    : null,
                x.PreviousStatus,
                x.NewStatus,
                x.Comments,
                x.OccurredAtUtc))
            .ToArray();

        return new PpmpResponse(
            ppmp.Id,
            ppmp.FiscalYearId,
            ppmp.DepartmentId,
            ppmp.CreatedByEmployeeId,
            ppmp.Code,
            ppmp.Description,
            ppmp.Status.ToString(),
            ppmp.TotalEstimatedBudget,
            ppmp.SubmittedAtUtc,
            ppmp.ApprovedAtUtc,
            ppmp.CreatedAtUtc,
            ppmp.UpdatedAtUtc,
            items,
            history);
    }

    private async Task<Ppmp?> GetVisiblePpmpAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var access = await accessContextProvider.GetAsync(cancellationToken);

        if (access is null)
            return null;

        if (access.HasGlobalAccess)
        {
            return await repository.GetByIdAsync(
                id, cancellationToken);
        }

        if (access.DepartmentId is Guid departmentId)
        {
            var ppmp = await repository.GetByIdInDepartmentAsync(
                id, departmentId, cancellationToken);

            if (ppmp is not null)
                return ppmp;
        }

        // A cross-department assigned approver may read the specific PPMP they
        // are assigned to act on. This is a narrow read-access lookup for one
        // PPMP; it never grants access to PPMP lists or other departments.
        if (await approvalAccessProvider.IsAssignedApproverAsync(
                id, access.EmployeeId, cancellationToken))
        {
            return await repository.GetByIdAsync(
                id, cancellationToken);
        }

        return null;
    }

    private async Task<Ppmp?> GetWritablePpmpAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var access = await accessContextProvider.GetAsync(cancellationToken);

        // Writes are always limited to the caller's own department.
        // data.global.read only widens read visibility; it never grants
        // create, update, delete, submit, approve, return, or reject rights.
        if (access?.DepartmentId is null)
            return null;

        return await repository.GetByIdInDepartmentForUpdateAsync(
            id, access.DepartmentId.Value, cancellationToken);
    }

    private async Task EnsureFiscalYearOpenAsync(
        Guid fiscalYearId,
        CancellationToken cancellationToken)
    {
        var fiscalYear = await fiscalYearRepository.GetByIdAsync(
            fiscalYearId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Fiscal year '{fiscalYearId}' was not found.");

        if (!fiscalYear.IsOpen)
            throw new InvalidOperationException(
                "The fiscal year is closed. PPMP submissions and approvals " +
                "are not allowed.");
    }

    private static void EnsureEditable(Ppmp ppmp)
    {
        if (!ppmp.IsEditable)
            throw new InvalidOperationException(
                "Only draft or returned-for-revision PPMPs can be edited. " +
                "Return the approved PPMP for revision before changing it.");
    }

    private static void EnsureInventoryItemEligible(
        PlanningInventoryItemInfo inventoryItem)
    {
        if (!inventoryItem.IsActive)
            throw new InvalidOperationException(
                $"Inventory item '{inventoryItem.ItemCode}' is inactive " +
                "and cannot be planned.");

        if (!inventoryItem.UnitOfMeasureIsActive)
            throw new InvalidOperationException(
                $"The unit of measure '{inventoryItem.UnitOfMeasureCode}' " +
                "is inactive, so this item cannot be planned.");
    }

    private static string NormalizeCode(string code) =>
        code?.Trim().ToUpperInvariant() ?? string.Empty;

    private static string? ParseStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
            return null;

        if (!Enum.TryParse<PpmpStatus>(status, ignoreCase: true, out var parsed))
            throw new ArgumentException(
                $"'{status}' is not a valid PPMP status.");

        return parsed.ToString();
    }
}
