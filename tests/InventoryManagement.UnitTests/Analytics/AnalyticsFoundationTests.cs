using BuildingBlocks.Application.Security;
using Reporting.Application.DTOs.Analytics;
using Reporting.Application.Interfaces;
using Reporting.Application.Services;

namespace InventoryManagement.UnitTests.Analytics;

public class AnalyticsFoundationTests
{
    private static readonly Guid DepartmentA = Guid.NewGuid();
    private static readonly Guid DepartmentB = Guid.NewGuid();
    private static readonly Guid ProcessingDepartment = Guid.NewGuid();

    [Fact]
    public async Task GlobalScope_UsesRequestedDepartmentAndAllowsOverview()
    {
        var harness = new ServiceHarness(
            Access(
                DepartmentA,
                AccessPermissions.DataGlobalRead,
                "inventory.stock.read"));

        var scope = await harness.Service.ResolveScopeAsync(
            new AnalyticsFilterRequest { DepartmentId = DepartmentB },
            harness.Access!,
            CancellationToken.None);

        Assert.Equal("Global", scope.AccessScope);
        Assert.True(scope.IsGlobal);
        Assert.True(scope.IncludeAllForOperations);
        Assert.Equal(DepartmentB, scope.DepartmentId);
    }

    [Fact]
    public async Task RequestingDepartment_CannotFilterAnotherDepartment()
    {
        var harness = new ServiceHarness(Access(DepartmentA, "requisitions.read"));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            harness.Service.ResolveScopeAsync(
                new AnalyticsFilterRequest { DepartmentId = DepartmentB },
                harness.Access!,
                CancellationToken.None));
    }

    [Fact]
    public async Task MissingAccessContext_IsDenied()
    {
        var harness = new ServiceHarness(access: null);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            harness.Service.GetSummaryAsync(new AnalyticsFilterRequest()));
    }

    [Fact]
    public async Task NullDepartmentWithoutGlobalAccess_IsDenied()
    {
        var harness = new ServiceHarness(Access(departmentId: null));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            harness.Service.GetSummaryAsync(new AnalyticsFilterRequest()));
    }

    [Fact]
    public async Task ProcessingDepartment_IsClassifiedAndKeepsOwnDepartmentForDepartmentSections()
    {
        var harness = new ServiceHarness(Access(ProcessingDepartment, "fulfillment.read"));

        var scope = await harness.Service.ResolveScopeAsync(
            new AnalyticsFilterRequest(),
            harness.Access!,
            CancellationToken.None);

        Assert.Equal("ProcessingDepartment", scope.AccessScope);
        Assert.True(scope.IsProcessingDepartment);
        Assert.True(scope.IncludeAllForOperations);
        Assert.Equal(ProcessingDepartment, scope.DepartmentId);
    }

    [Fact]
    public async Task RequestingDepartment_IsRestrictedToOwnDepartment()
    {
        var harness = new ServiceHarness(Access(DepartmentA, "requisitions.read"));

        var scope = await harness.Service.ResolveScopeAsync(
            new AnalyticsFilterRequest(),
            harness.Access!,
            CancellationToken.None);

        Assert.Equal("RequestingDepartment", scope.AccessScope);
        Assert.False(scope.IncludeAllForOperations);
        Assert.Equal(DepartmentA, scope.DepartmentId);
    }

    [Fact]
    public async Task InvalidDateRange_IsRejected()
    {
        var harness = new ServiceHarness(Access(DepartmentA, "requisitions.read"));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            harness.Service.ResolveScopeAsync(
                new AnalyticsFilterRequest
                {
                    FromUtc = new DateTime(2026, 6, 2, 0, 0, 0, DateTimeKind.Utc),
                    ToUtc = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                harness.Access!,
                CancellationToken.None));
    }

    [Fact]
    public async Task DateRangeBeyondConfiguredCap_IsRejected()
    {
        var harness = new ServiceHarness(
            Access(DepartmentA, "requisitions.read"),
            maxRangeDays: 30);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            harness.Service.ResolveScopeAsync(
                new AnalyticsFilterRequest
                {
                    FromUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    ToUtc = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                harness.Access!,
                CancellationToken.None));
    }

    [Fact]
    public async Task DefaultPeriod_UsesActiveFiscalYearWhenAvailable()
    {
        var harness = new ServiceHarness(
            Access(DepartmentA, "requisitions.read"),
            fiscalFrom: new DateTime(2026, 1, 1),
            fiscalTo: new DateTime(2026, 12, 31));

        var scope = await harness.Service.ResolveScopeAsync(
            new AnalyticsFilterRequest(),
            harness.Access!,
            CancellationToken.None);

        Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), scope.FromUtc);
        Assert.Equal(new DateTime(2026, 12, 31, 23, 59, 59, DateTimeKind.Utc), scope.ToUtc);
        Assert.Equal("monthly", scope.Grouping);
    }

    [Fact]
    public async Task Grouping_ChangesWithRangeLength()
    {
        var harness = new ServiceHarness(Access(DepartmentA, "requisitions.read"));

        var daily = await harness.Service.ResolveScopeAsync(
            new AnalyticsFilterRequest
            {
                FromUtc = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
                ToUtc = new DateTime(2026, 6, 15, 0, 0, 0, DateTimeKind.Utc)
            },
            harness.Access!,
            CancellationToken.None);
        var weekly = await harness.Service.ResolveScopeAsync(
            new AnalyticsFilterRequest
            {
                FromUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                ToUtc = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
            },
            harness.Access!,
            CancellationToken.None);
        var monthly = await harness.Service.ResolveScopeAsync(
            new AnalyticsFilterRequest
            {
                FromUtc = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                ToUtc = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc)
            },
            harness.Access!,
            CancellationToken.None);

        Assert.Equal("daily", daily.Grouping);
        Assert.Equal("weekly", weekly.Grouping);
        Assert.Equal("monthly", monthly.Grouping);
    }

    [Fact]
    public async Task Summary_RequestsOnlyPermittedSections()
    {
        var harness = new ServiceHarness(
            Access(DepartmentA, "inventory.stock.read"));

        await harness.Service.GetSummaryAsync(new AnalyticsFilterRequest());

        Assert.True(harness.Repository.LastIncludeInventory);
        Assert.False(harness.Repository.LastIncludeRequisitions);
        Assert.False(harness.Repository.LastIncludeFulfillment);
    }

    private static AccessContext Access(
        Guid? departmentId,
        params string[] permissions)
    {
        return new AccessContext(
            Guid.NewGuid(),
            Guid.NewGuid(),
            departmentId,
            permissions);
    }

    private sealed class ServiceHarness
    {
        public ServiceHarness(
            AccessContext? access,
            int maxRangeDays = 730,
            DateTime? fiscalFrom = null,
            DateTime? fiscalTo = null)
        {
            Access = access;

            Repository = new FakeAnalyticsRepository
            {
                ProcessingDepartmentId = ProcessingDepartment,
                FiscalFrom = fiscalFrom,
                FiscalTo = fiscalTo
            };

            Service = new AnalyticsService(
                Repository,
                new FakeAccessContextProvider(access),
                new AnalyticsOptions { MaxRangeDays = maxRangeDays });
        }

        public AccessContext? Access { get; }

        public FakeAnalyticsRepository Repository { get; }

        public AnalyticsService Service { get; }
    }

    private sealed class FakeAccessContextProvider(AccessContext? access)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(access);
        }
    }

    private sealed class FakeAnalyticsRepository : IAnalyticsRepository
    {
        public Guid? ProcessingDepartmentId { get; init; }

        public DateTime? FiscalFrom { get; init; }

        public DateTime? FiscalTo { get; init; }

        public bool LastIncludeInventory { get; private set; }

        public bool LastIncludeRequisitions { get; private set; }

        public bool LastIncludeFulfillment { get; private set; }

        public Task<(DateTime? FromUtc, DateTime? ToUtc)>
            GetActiveFiscalYearRangeAsync(
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult((FiscalFrom, FiscalTo));
        }

        public Task<Guid?> GetProcessingDepartmentIdAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(ProcessingDepartmentId);
        }

        public Task<AnalyticsSummaryResponse> GetSummaryAsync(
            AnalyticsQueryScope scope,
            bool includeInventory,
            bool includeRequisitions,
            bool includeFulfillment,
            CancellationToken cancellationToken = default)
        {
            LastIncludeInventory = includeInventory;
            LastIncludeRequisitions = includeRequisitions;
            LastIncludeFulfillment = includeFulfillment;

            return Task.FromResult(new AnalyticsSummaryResponse(
                scope.AccessScope,
                scope.FromUtc,
                scope.ToUtc,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                []));
        }

        public Task<InventoryAnalyticsResponse> GetInventoryAsync(
            AnalyticsQueryScope scope,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new InventoryAnalyticsResponse(
                scope.AccessScope,
                scope.FromUtc,
                scope.ToUtc,
                scope.Grouping,
                0,
                0m,
                0,
                0,
                0m,
                0m,
                0m,
                0m,
                null,
                [],
                [],
                [],
                [],
                [],
                []));
        }

        public Task<RequisitionAnalyticsResponse> GetRequisitionsAsync(
            AnalyticsQueryScope scope,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new RequisitionAnalyticsResponse(
                scope.AccessScope,
                scope.FromUtc,
                scope.ToUtc,
                scope.Grouping,
                0,
                0,
                0,
                0,
                0,
                null,
                null,
                0,
                false,
                [],
                [],
                [],
                []));
        }

        public Task<FulfillmentAnalyticsResponse> GetFulfillmentAsync(
            AnalyticsQueryScope scope,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new FulfillmentAnalyticsResponse(
                scope.AccessScope,
                scope.FromUtc,
                scope.ToUtc,
                scope.Grouping,
                0,
                0,
                null,
                null,
                0,
                [],
                [],
                []));
        }

                public Task<DeliveryAnalyticsResponse> GetDeliveryAsync(
            AnalyticsQueryScope scope,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new DeliveryAnalyticsResponse(
                scope.AccessScope,
                scope.FromUtc,
                scope.ToUtc,
                scope.Grouping,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                [],
                []));
        }

        public Task<PpmpAnalyticsResponse> GetPpmpAsync(
            AnalyticsQueryScope scope,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new PpmpAnalyticsResponse(
                scope.AccessScope,
                scope.FromUtc,
                scope.ToUtc,
                0,
                0m,
                0m,
                0m,
                null,
                false,
                [],
                [],
                [],
                []));
        }
    }
}
