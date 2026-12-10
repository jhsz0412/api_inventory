using Planning.Application.DTOs.Ppmps;

namespace Planning.Application.Contracts;

public interface IPpmpService
{
    Task<PpmpResponse> CreateAsync(
        CreatePpmpRequest request,
        Guid? actorEmployeeId = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PpmpResponse>> GetAllAsync(
        PpmpFilterRequest filter,
        CancellationToken cancellationToken = default);

    Task<PpmpResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<PpmpResponse?> UpdateAsync(
        Guid id,
        UpdatePpmpRequest request,
        Guid? actorEmployeeId = null,
        CancellationToken cancellationToken = default);

    Task<PpmpResponse?> SubmitAsync(
        Guid id,
        Guid? actorEmployeeId = null,
        string? comments = null,
        CancellationToken cancellationToken = default);

    Task<PpmpResponse?> ApproveAsync(
        Guid id,
        Guid? actorEmployeeId = null,
        string? comments = null,
        CancellationToken cancellationToken = default);

    Task<PpmpResponse?> ReturnForRevisionAsync(
        Guid id,
        Guid? actorEmployeeId = null,
        string? comments = null,
        CancellationToken cancellationToken = default);

    Task<PpmpResponse?> RejectAsync(
        Guid id,
        Guid? actorEmployeeId = null,
        string? comments = null,
        CancellationToken cancellationToken = default);

    Task<PpmpResponse?> AddItemAsync(
        Guid ppmpId,
        AddPpmpItemRequest request,
        Guid? actorEmployeeId = null,
        CancellationToken cancellationToken = default);

    Task<PpmpResponse?> UpdateItemAsync(
        Guid ppmpId,
        Guid ppmpItemId,
        UpdatePpmpItemRequest request,
        Guid? actorEmployeeId = null,
        CancellationToken cancellationToken = default);

    Task<PpmpResponse?> RemoveItemAsync(
        Guid ppmpId,
        Guid ppmpItemId,
        Guid? actorEmployeeId = null,
        CancellationToken cancellationToken = default);

    Task<PpmpUtilizationResponse?> GetUtilizationAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default);

    Task<PpmpItemUtilizationResponse?> GetItemUtilizationAsync(
        Guid ppmpId,
        Guid ppmpItemId,
        CancellationToken cancellationToken = default);

    Task<PpmpItemAvailabilityResponse?> GetItemAvailabilityAsync(
        Guid ppmpItemId,
        CancellationToken cancellationToken = default);

    Task<bool?> IsFiscalYearOpenAsync(
        Guid fiscalYearId,
        CancellationToken cancellationToken = default);
}
