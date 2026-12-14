using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Contracts;
using Requisitions.Application.Services;
using Requisitions.Domain.Entities;

namespace InventoryManagement.UnitTests.Requisitions;

/// <summary>
/// Regression tests for the GET /api/requisitions listing path. The employee
/// and department lookups both read the scoped OrganizationDbContext, so the
/// requisition service must never start them at the same time.
/// </summary>
public class RequisitionLookupConcurrencyTests
{
    private static readonly Guid OtherDepartmentId = Guid.NewGuid();

    [Fact]
    public async Task GetAllAsync_SharedOrganizationContext_RunsLookupsSequentially()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var own = await app.CreateDraftAsync(
            receivedByEmployeeId: app.ReceivingEmployeeId);

        var directory = new SharedDbContextOrganizationDirectory(
            app.Organization);

        var service = CreateService(
            app,
            directory,
            new AccessContext(
                Guid.NewGuid(),
                app.RequesterId,
                app.DepartmentId,
                []));

        // Act
        var result = await service.GetAllAsync();

        // Assert
        Assert.False(directory.SawOverlappingOperations);

        var response = Assert.Single(result);
        Assert.Equal(own.Id, response.Id);
        Assert.Equal("RC-001", response.ResponsibilityCenterCode);
        Assert.NotNull(response.Department);
        Assert.Equal("RC-001", response.Department!.Code);
        Assert.Equal("EMP-001", response.RequestedBy!.EmployeeNumber);
        Assert.Equal("EMP-002", response.ReceivedBy!.EmployeeNumber);
    }

    [Fact]
    public async Task GetAllAsync_SharedOrganizationContext_KeepsDepartmentIsolation()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var own = await app.CreateDraftAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var directory = new SharedDbContextOrganizationDirectory(
            app.Organization);

        var service = CreateService(
            app,
            directory,
            new AccessContext(
                Guid.NewGuid(),
                app.RequesterId,
                app.DepartmentId,
                []));

        // Act
        var result = await service.GetAllAsync();

        // Assert
        Assert.False(directory.SawOverlappingOperations);
        Assert.Equal(own.Id, Assert.Single(result).Id);
        Assert.DoesNotContain(result, requisition => requisition.Id == other.Id);
    }

    private static RequisitionService CreateService(
        RequisitionTestApp app,
        IRequisitionOrganizationDirectory directory,
        AccessContext accessContext)
    {
        return new RequisitionService(
            app.Repository,
            app.Inventory,
            app.Ppmp,
            directory,
            app.Approvals,
            new FakeAccessContextProvider(accessContext));
    }

    private static async Task<Requisition> SeedRequisitionAsync(
        RequisitionTestApp app,
        Guid departmentId)
    {
        var sequence = await app.Db.Requisitions.CountAsync() + 1;

        var requisition = new Requisition(
            Guid.NewGuid(),
            departmentId,
            app.FiscalYearId,
            "Seeded requisition");

        requisition.AssignRequisitionNumber($"CS-26-12-{sequence:D3}");

        requisition.AddItem(new RequisitionItem(
            requisition.Id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            5m,
            10m));

        app.Db.Requisitions.Add(requisition);
        await app.Db.SaveChangesAsync();

        return requisition;
    }

    /// <summary>
    /// Wraps the organization test directory with the same concurrency rule
    /// that EF Core applies to a DbContext: a second operation must not start
    /// while the first one is still running.
    /// </summary>
    private sealed class SharedDbContextOrganizationDirectory(
        FakeRequisitionOrganizationDirectory inner)
        : IRequisitionOrganizationDirectory
    {
        private int _activeOperations;

        public bool SawOverlappingOperations { get; private set; }

        public Task<IReadOnlyDictionary<Guid, RequisitionEmployeeInfo>>
            GetEmployeesAsync(
                IReadOnlyCollection<Guid> employeeIds,
                CancellationToken cancellationToken = default)
        {
            return RunAsync(
                () => inner.GetEmployeesAsync(employeeIds, cancellationToken));
        }

        public Task<IReadOnlyDictionary<Guid, RequisitionDepartmentInfo>>
            GetDepartmentsAsync(
                IReadOnlyCollection<Guid> departmentIds,
                CancellationToken cancellationToken = default)
        {
            return RunAsync(
                () => inner.GetDepartmentsAsync(
                    departmentIds,
                    cancellationToken));
        }

        private async Task<T> RunAsync<T>(Func<Task<T>> operation)
        {
            var activeOperations = Interlocked.Increment(
                ref _activeOperations);

            try
            {
                if (activeOperations > 1)
                {
                    SawOverlappingOperations = true;

                    throw new InvalidOperationException(
                        "A second operation was started on this context " +
                        "instance before a previous operation completed.");
                }

                // Simulate database latency so that an overlapping call can
                // observe the first operation still in flight.
                await Task.Delay(20);

                return await operation();
            }
            finally
            {
                Interlocked.Decrement(ref _activeOperations);
            }
        }
    }
}
