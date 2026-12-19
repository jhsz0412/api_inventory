using Delivery.Application.Interfaces;
using Delivery.Domain.Enums;
using Delivery.Infrastructure.Persistence;
using Fulfillment.Application.Contracts;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using Requisitions.Application.Contracts;
using Requisitions.Application.Interfaces;
using DeliveryEntity = Delivery.Domain.Entities.Delivery;

namespace InventoryManagement.Api.Integrations;

public sealed class ReceivingDeliverySource(
    DeliveryDbContext deliveryDb,
    OrganizationDbContext organizationDb,
    IRequisitionDeliveryLookup requisitions,
    IRequisitionIssuanceService issuances) : IReceivingDeliverySource, IDeliveryReturnScope
{
    public async Task<IReadOnlyList<ReceivingDelivery>> GetDispatchedAsync(
        CancellationToken token, Guid? requisitionId = null)
    {
        var rows = await deliveryDb.Deliveries.AsNoTracking().Include(delivery => delivery.Items)
            .Where(delivery => delivery.Status == DeliveryStatus.Dispatched &&
                delivery.DispatchedAtUtc.HasValue && delivery.IssuanceId.HasValue &&
                (!requisitionId.HasValue || delivery.RequisitionId == requisitionId.Value))
            .OrderByDescending(delivery => delivery.DispatchedAtUtc).ToListAsync(token);
        return await MapAsync(rows, token);
    }

    public async Task<ReceivingDelivery?> GetByIdAsync(Guid id, CancellationToken token)
    {
        var delivery = await deliveryDb.Deliveries.AsNoTracking()
            .Include(row => row.Items).SingleOrDefaultAsync(row => row.Id == id, token);
        return delivery is null ? null : (await MapAsync([delivery], token)).Single();
    }

    public async Task<ReceivingIssuance?> GetIssuanceAsync(Guid id, CancellationToken token)
    {
        var issuance = await issuances.GetByIdForIntegrationAsync(id, token);
        return issuance is null ? null : new ReceivingIssuance(issuance.Id, issuance.RequisitionId,
            issuance.IssuanceNumber, issuance.Status, issuance.Items.Select(item =>
                new ReceivingIssuanceLine(item.Id, item.RequisitionItemId, item.InventoryItemId,
                    item.StorageLocationId, item.QuantityIssued, item.ItemName, item.UnitOfMeasure,
                    item.StorageLocationCode)).ToArray());
    }

    public async Task<IReadOnlyList<ReceivingEmployee>> GetActiveReceiversAsync(CancellationToken token)
    {
        var people = await (from employee in organizationDb.Employees.AsNoTracking()
            join department in organizationDb.Departments.AsNoTracking() on employee.DepartmentId equals department.Id
            where employee.IsActive && department.IsActive
            orderby employee.LastName, employee.FirstName, employee.EmployeeNumber
            select new { employee.Id, employee.FirstName, employee.MiddleName, employee.LastName,
                employee.DepartmentId, Department = department.Name }).ToListAsync(token);
        return people.Select(person => new ReceivingEmployee(person.Id,
            string.Join(" ", new[] { person.FirstName, person.MiddleName, person.LastName }
                .OfType<string>().Where(part => !string.IsNullOrWhiteSpace(part))),
            person.DepartmentId, person.Department)).ToArray();
    }

    public Task<bool> HasDeliveryAsync(Guid issuanceId, CancellationToken token) =>
        deliveryDb.Deliveries.AnyAsync(delivery => delivery.IssuanceId == issuanceId &&
            delivery.Status != DeliveryStatus.Cancelled, token);

    private async Task<IReadOnlyList<ReceivingDelivery>> MapAsync(IReadOnlyList<DeliveryEntity> rows, CancellationToken token)
    {
        var references = await requisitions.GetDispatchReferencesAsync(
            rows.Select(row => row.RequisitionId).Distinct().ToArray(), token);
        return rows.Select(row =>
        {
            var reference = references.GetValueOrDefault(row.RequisitionId);
            return new ReceivingDelivery(row.Id, row.DeliveryNumber, row.RequisitionId,
                reference?.RequisitionNumber, reference?.DepartmentName, reference?.FulfillmentId, row.IssuanceId,
                row.DispatchedAtUtc, row.Status == DeliveryStatus.Dispatched, row.Items.Select(item =>
                    new ReceivingDeliveryLine(item.Id, item.InventoryItemId, item.StorageLocationId,
                        item.QuantityPrepared)).ToArray());
        }).ToArray();
    }
}
