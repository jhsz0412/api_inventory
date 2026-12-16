using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Services;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;
using Requisitions.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Requisitions;

/// <summary>
/// Phase 4 ownership tests for warehouse issuance, return, and correction
/// documents. Ownership is always resolved through the parent requisition.
/// </summary>
public class RequisitionWarehouseDepartmentVisibilityTests
{
    [Fact]
    public async Task GetByRequisitionIdAsync_OtherDepartment_ReturnsEmpty()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateIssuanceService(
            app.StandardAccessContext);

        var result = await service.GetByRequisitionIdAsync(
            app.OtherRequisition.Id);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetByRequisitionIdAsync_GlobalRead_ReturnsOtherDepartmentIssuances()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateIssuanceService(
            app.GlobalReadAccessContext);

        var result = await service.GetByRequisitionIdAsync(
            app.OtherRequisition.Id);

        Assert.Contains(result, issuance => issuance.Id == app.OtherIssuance.Id);
        Assert.All(
            result,
            issuance =>
                Assert.Equal(app.OtherRequisition.Id, issuance.RequisitionId));
    }

    [Fact]
    public async Task GetByRequisitionIdAsync_MissingAccessContext_ReturnsEmpty()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateIssuanceService(accessContext: null);

        var result = await service.GetByRequisitionIdAsync(
            app.OwnRequisition.Id);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetByIdAsync_OwnDepartment_ReturnsIssuance()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateIssuanceService(
            app.StandardAccessContext);

        var result = await service.GetByIdAsync(app.OwnIssuance.Id);

        Assert.NotNull(result);
        Assert.Equal(app.OwnIssuance.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_OtherDepartment_ReturnsNull()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateIssuanceService(
            app.StandardAccessContext);

        var result = await service.GetByIdAsync(app.OtherIssuance.Id);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_GlobalRead_ReturnsOtherDepartmentIssuance()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateIssuanceService(
            app.GlobalReadAccessContext);

        var result = await service.GetByIdAsync(app.OtherIssuance.Id);

        Assert.NotNull(result);
        Assert.Equal(app.OtherIssuance.Id, result.Id);
    }

    [Fact]
    public async Task CreateAsync_OtherDepartment_ThrowsKeyNotFound()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateIssuanceService(
            app.StandardAccessContext);

        // Act and assert: another department's requisition must look missing.
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CreateAsync(
                app.OtherRequisition.Id,
                app.CreateIssuanceRequest(),
                app.EmployeeId));
    }

    [Fact]
    public async Task CreateAsync_GlobalAccessEmployee_IssuesOtherDepartmentRequisition()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        // Global access (data.global.read, held by the System Administrator)
        // may issue any requisition regardless of department membership.
        var service = app.CreateIssuanceService(
            app.GlobalReadAccessContext);

        var result = await service.CreateAsync(
            app.OtherRequisition.Id,
            app.CreateIssuanceRequest(app.OtherRequisition),
            app.EmployeeId);

        Assert.Equal("Issued", result.Status);
        Assert.Equal(
            app.OtherRequisition.RequisitionNumber,
            result.RequisitionNumber);
    }

    [Fact]
    public async Task CreateAsync_RequestingDepartmentWithoutProcessingDesignation_IsDenied()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        // Phase 7 centralized issuance: an ordinary requesting department
        // employee can no longer issue stock, even for its own requisition.
        var service = app.CreateIssuanceService(
            app.StandardAccessContext);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CreateAsync(
                app.OwnRequisition.Id,
                app.CreateIssuanceRequest(app.OwnRequisition),
                app.EmployeeId));
    }

    [Fact]
    public async Task CreateAsync_ProcessingDepartment_IssuesOtherDepartmentRequisition()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateIssuanceService(
            app.ProcessingAccessContext);

        var result = await service.CreateAsync(
            app.OtherRequisition.Id,
            app.CreateIssuanceRequest(app.OtherRequisition),
            app.ProcessingEmployeeId);

        Assert.Equal("Issued", result.Status);
        Assert.Equal(
            app.OtherRequisition.RequisitionNumber,
            result.RequisitionNumber);
    }

    [Fact]
    public async Task CreateAsync_ProcessingDepartment_IssuesOwnDepartmentRequisition()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateIssuanceService(
            app.ProcessingAccessContext);

        var result = await service.CreateAsync(
            app.OwnRequisition.Id,
            app.CreateIssuanceRequest(app.OwnRequisition),
            app.ProcessingEmployeeId);

        Assert.Equal("Issued", result.Status);
    }

    [Fact]
    public async Task CreateAsync_MissingAccessContext_ThrowsKeyNotFound()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateIssuanceService(accessContext: null);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CreateAsync(
                app.OwnRequisition.Id,
                app.CreateIssuanceRequest(),
                app.EmployeeId));
    }

    [Fact]
    public async Task GetByIssuanceIdAsync_OtherDepartmentReturns_ReturnsEmpty()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateReturnService(
            app.StandardAccessContext);

        var result = await service.GetByIssuanceIdAsync(
            app.OtherIssuance.Id);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetByIssuanceIdAsync_GlobalRead_ReturnsOtherDepartmentReturns()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateReturnService(
            app.GlobalReadAccessContext);

        var result = await service.GetByIssuanceIdAsync(
            app.OtherIssuance.Id);

        Assert.Equal(app.OtherReturn.Id, Assert.Single(result).Id);
    }

    [Fact]
    public async Task GetReturnByIdAsync_OwnDepartment_ReturnsReturn()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateReturnService(
            app.StandardAccessContext);

        var result = await service.GetByIdAsync(app.OwnReturn.Id);

        Assert.NotNull(result);
        Assert.Equal(app.OwnReturn.Id, result.Id);
    }

    [Fact]
    public async Task GetReturnByIdAsync_OtherDepartment_ReturnsNull()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateReturnService(
            app.StandardAccessContext);

        var result = await service.GetByIdAsync(app.OtherReturn.Id);

        Assert.Null(result);
    }

    [Fact]
    public async Task CreateReturnAsync_OtherDepartment_ThrowsKeyNotFound()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateReturnService(
            app.StandardAccessContext);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CreateAsync(
                app.OtherIssuance.Id,
                app.CreateReturnRequest(app.OtherIssuance),
                app.EmployeeId));
    }

    [Fact]
    public async Task CreateReturnAsync_OtherDepartmentDraftIssuance_ThrowsKeyNotFound()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateReturnService(
            app.StandardAccessContext);

        // A foreign issuance must look missing even when it is not issued.
        // Otherwise the error differs by status and discloses that the
        // document exists in another department.
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CreateAsync(
                app.OtherDraftIssuance.Id,
                app.CreateReturnRequest(app.OtherDraftIssuance),
                app.EmployeeId));
    }

    [Fact]
    public async Task CreateReturnAsync_GlobalReadAcrossDepartments_ThrowsKeyNotFound()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        // data.global.read widens read visibility only. It must never
        // authorize receiving returned stock for another department.
        var service = app.CreateReturnService(
            app.GlobalReadAccessContext);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CreateAsync(
                app.OtherUncorrectedIssuance.Id,
                app.CreateReturnRequest(app.OtherUncorrectedIssuance),
                app.EmployeeId));
    }

    [Fact]
    public async Task CreateReturnAsync_OwnDepartment_CreatesReturn()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateReturnService(
            app.StandardAccessContext);

        var result = await service.CreateAsync(
            app.OwnUncorrectedIssuance.Id,
            app.CreateReturnRequest(app.OwnUncorrectedIssuance),
            app.EmployeeId);

        Assert.NotNull(result);
        Assert.Equal(
            app.OwnUncorrectedIssuance.Id,
            result.IssuanceDocumentId);
    }

    [Fact]
    public async Task GetByIssuanceIdAsync_OtherDepartmentCorrections_ReturnsEmpty()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateCorrectionService(
            app.StandardAccessContext);

        var result = await service.GetByIssuanceIdAsync(
            app.OtherIssuance.Id);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetByIssuanceIdAsync_GlobalRead_ReturnsOtherDepartmentCorrections()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateCorrectionService(
            app.GlobalReadAccessContext);

        var result = await service.GetByIssuanceIdAsync(
            app.OtherIssuance.Id);

        Assert.Equal(app.OtherCorrection.Id, Assert.Single(result).Id);
    }

    [Fact]
    public async Task GetCorrectionByIdAsync_OwnDepartment_ReturnsCorrection()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateCorrectionService(
            app.StandardAccessContext);

        var result = await service.GetByIdAsync(app.OwnCorrection.Id);

        Assert.NotNull(result);
        Assert.Equal(app.OwnCorrection.Id, result.Id);
    }

    [Fact]
    public async Task GetCorrectionByIdAsync_OtherDepartment_ReturnsNull()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateCorrectionService(
            app.StandardAccessContext);

        var result = await service.GetByIdAsync(app.OtherCorrection.Id);

        Assert.Null(result);
    }

    [Fact]
    public async Task CreateCorrectionAsync_OtherDepartment_ThrowsKeyNotFound()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateCorrectionService(
            app.StandardAccessContext);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CreateAsync(
                app.OtherIssuance.Id,
                app.CreateCorrectionRequest(app.OtherIssuance),
                app.EmployeeId));
    }

    [Fact]
    public async Task CreateCorrectionAsync_OtherDepartmentDraftIssuance_ThrowsKeyNotFound()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateCorrectionService(
            app.StandardAccessContext);

        // A foreign issuance must look missing even when it is not issued,
        // so the response does not disclose the document's status.
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CreateAsync(
                app.OtherDraftIssuance.Id,
                app.CreateCorrectionRequest(app.OtherDraftIssuance),
                app.EmployeeId));
    }

    [Fact]
    public async Task CreateCorrectionAsync_GlobalReadAcrossDepartments_ThrowsKeyNotFound()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        // data.global.read widens read visibility only. It must never
        // authorize correcting another department's issuance.
        var service = app.CreateCorrectionService(
            app.GlobalReadAccessContext);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CreateAsync(
                app.OtherUncorrectedIssuance.Id,
                app.CreateCorrectionRequest(app.OtherUncorrectedIssuance),
                app.EmployeeId));
    }

    [Fact]
    public async Task CreateCorrectionAsync_OwnDepartment_CreatesCorrection()
    {
        await using var app = await WarehouseTestApp.CreateAsync();

        var service = app.CreateCorrectionService(
            app.StandardAccessContext);

        var result = await service.CreateAsync(
            app.OwnUncorrectedIssuance.Id,
            app.CreateCorrectionRequest(app.OwnUncorrectedIssuance),
            app.EmployeeId);

        Assert.NotNull(result);
        Assert.Equal(
            app.OwnUncorrectedIssuance.Id,
            result.IssuanceDocumentId);
    }

    private static AccessContext CreateAccessContext(
        Guid? departmentId,
        params string[] permissions)
    {
        return new AccessContext(
            Guid.NewGuid(),
            Guid.NewGuid(),
            departmentId,
            permissions);
    }

    private sealed class WarehouseTestApp : IAsyncDisposable
    {
        private readonly RequisitionsDbContext _db;
        private readonly RequisitionRepository _requisitionRepository;
        private readonly RequisitionIssuanceRepository _issuanceRepository;
        private readonly RequisitionIssuanceReturnRepository _returnRepository;
        private readonly RequisitionIssuanceCorrectionRepository
            _correctionRepository;
        private readonly RequisitionReturnNumberSequenceRepository
            _returnSequenceRepository;
        private readonly RequisitionCorrectionNumberSequenceRepository
            _correctionSequenceRepository;
        private readonly FakeRequisitionOrganizationDirectory _organization;
        private readonly FakeRequisitionApprovalSummaryProvider _approvals;
        private readonly FakeIssuanceUnitOfWork _unitOfWork;
        private readonly Guid _processingDepartmentId;

        private WarehouseTestApp(
            RequisitionsDbContext db,
            RequisitionRepository requisitionRepository,
            RequisitionIssuanceRepository issuanceRepository,
            RequisitionIssuanceReturnRepository returnRepository,
            RequisitionIssuanceCorrectionRepository correctionRepository,
            RequisitionReturnNumberSequenceRepository returnSequenceRepository,
            RequisitionCorrectionNumberSequenceRepository correctionSequenceRepository,
            FakeRequisitionOrganizationDirectory organization,
            FakeRequisitionApprovalSummaryProvider approvals,
            FakeIssuanceUnitOfWork unitOfWork,
            Guid ownDepartmentId,
            Guid otherDepartmentId,
            Guid processingDepartmentId,
            Guid employeeId,
            Guid processingEmployeeId,
            Requisition ownRequisition,
            Requisition otherRequisition,
            RequisitionIssuance ownIssuance,
            RequisitionIssuance ownUncorrectedIssuance,
            RequisitionIssuance otherIssuance,
            RequisitionIssuance otherUncorrectedIssuance,
            RequisitionIssuance otherDraftIssuance,
            RequisitionIssuanceReturn ownReturn,
            RequisitionIssuanceReturn otherReturn,
            RequisitionIssuanceCorrection ownCorrection,
            RequisitionIssuanceCorrection otherCorrection)
        {
            _db = db;
            _requisitionRepository = requisitionRepository;
            _issuanceRepository = issuanceRepository;
            _returnRepository = returnRepository;
            _correctionRepository = correctionRepository;
            _returnSequenceRepository = returnSequenceRepository;
            _correctionSequenceRepository = correctionSequenceRepository;
            _organization = organization;
            _approvals = approvals;
            _unitOfWork = unitOfWork;
            OwnDepartmentId = ownDepartmentId;
            OtherDepartmentId = otherDepartmentId;
            _processingDepartmentId = processingDepartmentId;
            ProcessingDepartmentId = processingDepartmentId;
            EmployeeId = employeeId;
            ProcessingEmployeeId = processingEmployeeId;
            OwnRequisition = ownRequisition;
            OtherRequisition = otherRequisition;
            OwnIssuance = ownIssuance;
            OwnUncorrectedIssuance = ownUncorrectedIssuance;
            OtherIssuance = otherIssuance;
            OtherUncorrectedIssuance = otherUncorrectedIssuance;
            OtherDraftIssuance = otherDraftIssuance;
            OwnReturn = ownReturn;
            OtherReturn = otherReturn;
            OwnCorrection = ownCorrection;
            OtherCorrection = otherCorrection;
        }

        public Guid OwnDepartmentId { get; }

        public Guid OtherDepartmentId { get; }

        public Guid ProcessingDepartmentId { get; }

        public Guid EmployeeId { get; }

        public Guid ProcessingEmployeeId { get; }

        public Requisition OwnRequisition { get; }

        public Requisition OtherRequisition { get; }

        public RequisitionIssuance OwnIssuance { get; }

        /// <summary>
        /// A second issuance for the caller's own department that has no return
        /// or correction yet, used to prove owned-department warehouse
        /// operations remain functional.
        /// </summary>
        public RequisitionIssuance OwnUncorrectedIssuance { get; }

        public RequisitionIssuance OtherIssuance { get; }

        /// <summary>
        /// A second issuance for the other department that has no return or
        /// correction yet, used to prove the shared warehouse may create new
        /// documents across departments.
        /// </summary>
        public RequisitionIssuance OtherUncorrectedIssuance { get; }

        /// <summary>
        /// A foreign issuance that is still a draft. Used to prove that a
        /// non-issued document in another department also reports not found
        /// instead of a status-dependent error.
        /// </summary>
        public RequisitionIssuance OtherDraftIssuance { get; }

        public RequisitionIssuanceReturn OwnReturn { get; }

        public RequisitionIssuanceReturn OtherReturn { get; }

        public RequisitionIssuanceCorrection OwnCorrection { get; }

        public RequisitionIssuanceCorrection OtherCorrection { get; }

        public AccessContext StandardAccessContext =>
            CreateAccessContext(OwnDepartmentId);

        public AccessContext GlobalReadAccessContext =>
            CreateAccessContext(
                OwnDepartmentId,
                AccessPermissions.DataGlobalRead);

        public AccessContext ProcessingAccessContext =>
            new(Guid.NewGuid(), ProcessingEmployeeId, ProcessingDepartmentId, []);

        public static async Task<WarehouseTestApp> CreateAsync()
        {
            var db = new RequisitionsDbContext(
                new DbContextOptionsBuilder<RequisitionsDbContext>()
                    .UseInMemoryDatabase(
                        $"requisitions-warehouse-{Guid.NewGuid():N}")
                    .Options);

            var organization = new FakeRequisitionOrganizationDirectory();

            var ownDepartmentId = organization.AddDepartment(
                "RC-001",
                "Administration");
            var otherDepartmentId = organization.AddDepartment(
                "RC-002",
                "Finance");
            var processingDepartmentId = organization.AddDepartment(
                "WH-001",
                "Central Warehouse");

            var employeeId = organization.AddEmployee(
                ownDepartmentId,
                "EMP-001",
                "Maria",
                "Santos");
            var otherEmployeeId = organization.AddEmployee(
                otherDepartmentId,
                "EMP-002",
                "Juan",
                "Dela Cruz");
            var processingEmployeeId = organization.AddEmployee(
                processingDepartmentId,
                "EMP-003",
                "Ana",
                "Reyes");

            var ownRequisition = CreateRequisition(
                ownDepartmentId,
                employeeId,
                "CS-26-12-001");
            var otherRequisition = CreateRequisition(
                otherDepartmentId,
                otherEmployeeId,
                "CS-26-12-002");

            var ownIssuance = CreateIssuance(
                ownRequisition,
                employeeId,
                "ISS-202612-0001");
            var ownUncorrectedIssuance = CreateIssuance(
                ownRequisition,
                employeeId,
                "ISS-202612-0005");
            var otherIssuance = CreateIssuance(
                otherRequisition,
                otherEmployeeId,
                "ISS-202612-0002");
            var otherUncorrectedIssuance = CreateIssuance(
                otherRequisition,
                otherEmployeeId,
                "ISS-202612-0003");
            var otherDraftIssuance = CreateDraftIssuance(
                otherRequisition,
                otherEmployeeId,
                "ISS-202612-0004");

            var ownReturn = CreateReturn(
                ownIssuance,
                employeeId,
                "RTR-202612-0001");
            var otherReturn = CreateReturn(
                otherIssuance,
                otherEmployeeId,
                "RTR-202612-0002");

            var ownCorrection = CreateCorrection(
                ownIssuance,
                employeeId,
                "COR-202612-0001");
            var otherCorrection = CreateCorrection(
                otherIssuance,
                otherEmployeeId,
                "COR-202612-0002");

            db.Requisitions.AddRange(ownRequisition, otherRequisition);
            db.RequisitionIssuances.AddRange(
                ownIssuance,
                ownUncorrectedIssuance,
                otherIssuance,
                otherUncorrectedIssuance,
                otherDraftIssuance);
            db.RequisitionIssuanceReturns.AddRange(ownReturn, otherReturn);
            db.RequisitionIssuanceCorrections.AddRange(
                ownCorrection,
                otherCorrection);

            await db.SaveChangesAsync();

            return new WarehouseTestApp(
                db,
                new RequisitionRepository(db),
                new RequisitionIssuanceRepository(db),
                new RequisitionIssuanceReturnRepository(db),
                new RequisitionIssuanceCorrectionRepository(db),
                new RequisitionReturnNumberSequenceRepository(db),
                new RequisitionCorrectionNumberSequenceRepository(db),
                organization,
                new FakeRequisitionApprovalSummaryProvider(),
                new FakeIssuanceUnitOfWork(),
                ownDepartmentId,
                otherDepartmentId,
                processingDepartmentId,
                employeeId,
                processingEmployeeId,
                ownRequisition,
                otherRequisition,
                ownIssuance,
                ownUncorrectedIssuance,
                otherIssuance,
                otherUncorrectedIssuance,
                otherDraftIssuance,
                ownReturn,
                otherReturn,
                ownCorrection,
                otherCorrection);
        }

        public RequisitionIssuanceService CreateIssuanceService(
            AccessContext? accessContext)
        {
            return new RequisitionIssuanceService(
                _requisitionRepository,
                _issuanceRepository,
                new FakeIssuanceInventory(),
                _unitOfWork,
                _organization,
                _approvals,
                new FakeAccessContextProvider(accessContext),
                new FakeProcessingDepartmentDirectory(_processingDepartmentId));
        }

        public RequisitionIssuanceReturnService CreateReturnService(
            AccessContext? accessContext)
        {
            return new RequisitionIssuanceReturnService(
                _issuanceRepository,
                _returnRepository,
                _correctionRepository,
                _returnSequenceRepository,
                new FakeIssuanceInventory(),
                _unitOfWork,
                _requisitionRepository,
                new FakeAccessContextProvider(accessContext));
        }

        public RequisitionIssuanceCorrectionService CreateCorrectionService(
            AccessContext? accessContext)
        {
            return new RequisitionIssuanceCorrectionService(
                _issuanceRepository,
                _correctionRepository,
                _returnRepository,
                _correctionSequenceRepository,
                new FakeIssuanceInventory(),
                _unitOfWork,
                _requisitionRepository,
                new FakeAccessContextProvider(accessContext));
        }

        public CreateRequisitionIssuanceRequest CreateIssuanceRequest()
        {
            return CreateIssuanceRequest(OwnRequisition);
        }

        public CreateRequisitionIssuanceRequest CreateIssuanceRequest(
            Requisition requisition)
        {
            return new CreateRequisitionIssuanceRequest
            {
                RequestId = Guid.NewGuid(),
                Remarks = "Warehouse issuance.",
                Items =
                [
                    new CreateRequisitionIssuanceItemRequest
                    {
                        RequisitionItemId =
                            requisition.Items.Single().Id,
                        StorageLocationId = Guid.NewGuid(),
                        QuantityIssued = 1m
                    }
                ]
            };
        }

        public CreateRequisitionIssuanceReturnRequest CreateReturnRequest(
            RequisitionIssuance issuance)
        {
            return new CreateRequisitionIssuanceReturnRequest
            {
                RequestId = Guid.NewGuid(),
                Remarks = "Warehouse return.",
                Items =
                [
                    new CreateRequisitionIssuanceReturnItemRequest
                    {
                        IssuanceItemId = issuance.Items.Single().Id,
                        StorageLocationId = Guid.NewGuid(),
                        QuantityReturned = 1m
                    }
                ]
            };
        }

        public CreateRequisitionIssuanceCorrectionRequest
            CreateCorrectionRequest(RequisitionIssuance issuance)
        {
            return new CreateRequisitionIssuanceCorrectionRequest
            {
                RequestId = Guid.NewGuid(),
                Remarks = "Warehouse correction.",
                Items =
                [
                    new CreateRequisitionIssuanceCorrectionItemRequest
                    {
                        IssuanceItemId = issuance.Items.Single().Id,
                        CorrectedQuantity = 2m
                    }
                ]
            };
        }

        public ValueTask DisposeAsync()
        {
            return _db.DisposeAsync();
        }

        private static Requisition CreateRequisition(
            Guid departmentId,
            Guid requesterId,
            string number)
        {
            var requisition = new Requisition(
                requesterId,
                departmentId,
                Guid.NewGuid(),
                "Warehouse test requisition");

            requisition.AssignRequisitionNumber(number);
            requisition.AddItem(new RequisitionItem(
                requisition.Id,
                Guid.NewGuid(),
                Guid.NewGuid(),
                5m,
                10m));
            requisition.Submit();
            requisition.Approve();

            return requisition;
        }

        private static RequisitionIssuance CreateIssuance(
            Requisition requisition,
            Guid employeeId,
            string number)
        {
            var issuance = new RequisitionIssuance(
                number,
                requisition.Id,
                employeeId,
                Guid.NewGuid(),
                "Warehouse issuance.");

            issuance.AddItem(new RequisitionIssuanceItem(
                issuance.Id,
                requisition.Items.Single().Id,
                Guid.NewGuid(),
                Guid.NewGuid(),
                1m));

            issuance.MarkIssued();

            return issuance;
        }

        private static RequisitionIssuance CreateDraftIssuance(
            Requisition requisition,
            Guid employeeId,
            string number)
        {
            // No MarkIssued call, so the document stays in the Draft state.
            var issuance = new RequisitionIssuance(
                number,
                requisition.Id,
                employeeId,
                Guid.NewGuid(),
                "Warehouse issuance.");

            issuance.AddItem(new RequisitionIssuanceItem(
                issuance.Id,
                requisition.Items.Single().Id,
                Guid.NewGuid(),
                Guid.NewGuid(),
                1m));

            return issuance;
        }

        private static RequisitionIssuanceReturn CreateReturn(
            RequisitionIssuance issuance,
            Guid employeeId,
            string referenceNumber)
        {
            var returnDocument = new RequisitionIssuanceReturn(
                referenceNumber,
                issuance.RequisitionId,
                issuance.Id,
                Guid.NewGuid(),
                employeeId,
                "Warehouse return.");

            returnDocument.AddItem(new RequisitionIssuanceReturnItem(
                returnDocument.Id,
                issuance.Items.Single().Id,
                Guid.NewGuid(),
                1m));

            return returnDocument;
        }

        private static RequisitionIssuanceCorrection CreateCorrection(
            RequisitionIssuance issuance,
            Guid employeeId,
            string referenceNumber)
        {
            var correction = new RequisitionIssuanceCorrection(
                referenceNumber,
                issuance.RequisitionId,
                issuance.Id,
                Guid.NewGuid(),
                employeeId,
                "Warehouse correction.");

            correction.AddItem(new RequisitionIssuanceCorrectionItem(
                correction.Id,
                issuance.Items.Single().Id,
                2m,
                1m));

            return correction;
        }
    }

    private sealed class FakeIssuanceInventory
        : IRequisitionIssuanceInventoryService
    {
        // The visibility tests exercise the ownership gate, not the Inventory
        // module. The fake accepts every stock operation so a permitted cross-
        // department document can be created end to end.
        public Task ValidateAsync(
            RequisitionIssuanceStockContext context,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task IssueAsync(
            RequisitionIssuanceStockContext context,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<IReadOnlyDictionary<Guid, RequisitionIssuanceInventoryItemInfo>>
            GetItemsAsync(
                IReadOnlyCollection<Guid> inventoryItemIds,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult<
                IReadOnlyDictionary<Guid, RequisitionIssuanceInventoryItemInfo>>(
                new Dictionary<Guid, RequisitionIssuanceInventoryItemInfo>());
        }

        public Task<IReadOnlyDictionary<Guid, RequisitionIssuanceStorageLocationInfo>>
            GetStorageLocationsAsync(
                IReadOnlyCollection<Guid> storageLocationIds,
                CancellationToken cancellationToken = default)
        {
            var locations = storageLocationIds.ToDictionary(
                id => id,
                id => new RequisitionIssuanceStorageLocationInfo(
                    id,
                    "LOC-001",
                    "Storage Location",
                    "WH-001",
                    "Main Warehouse",
                    true));

            return Task.FromResult<
                IReadOnlyDictionary<Guid, RequisitionIssuanceStorageLocationInfo>>(
                locations);
        }

        public Task ReturnStockAtLocationAsync(
            IReadOnlyCollection<RequisitionIssuanceStockLine> lines,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task IssueStockAtLocationAsync(
            IReadOnlyCollection<RequisitionIssuanceStockLine> lines,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class FakeIssuanceUnitOfWork : IRequisitionIssuanceUnitOfWork
    {
        public Task<T> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default)
        {
            return operation(cancellationToken);
        }
    }
}
