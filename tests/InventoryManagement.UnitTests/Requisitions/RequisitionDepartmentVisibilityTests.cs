using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.DTOs;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace InventoryManagement.UnitTests.Requisitions;

/// <summary>
/// Phase 4 department isolation tests for the requisition application
/// service. Reads follow data.global.read, while every mutation is limited to
/// the caller's own department.
/// </summary>
public class RequisitionDepartmentVisibilityTests
{
    private static readonly Guid OtherDepartmentId = Guid.NewGuid();

    [Fact]
    public async Task GetAllAsync_StandardUser_ReturnsOnlyOwnDepartmentRequisitions()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var own = await app.CreateDraftAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.GetAllAsync();

        // Assert
        Assert.Equal(own.Id, Assert.Single(result).Id);
        Assert.DoesNotContain(result, requisition => requisition.Id == other.Id);
    }

    [Fact]
    public async Task GetAllAsync_GlobalRead_ReturnsAllDepartments()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var own = await app.CreateDraftAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContext(
                app.DepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act
        var result = await service.GetAllAsync();

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Contains(result, requisition => requisition.Id == own.Id);
        Assert.Contains(result, requisition => requisition.Id == other.Id);
    }

    [Fact]
    public async Task GetAllAsync_MissingAccessContext_ReturnsEmpty()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        await app.CreateDraftAsync();

        var service = app.CreateService(accessContext: null);

        // Act
        var result = await service.GetAllAsync();

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetAllAsync_NullDepartmentWithoutGlobalRead_ReturnsEmpty()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        await app.CreateDraftAsync();

        var service = app.CreateService(
            CreateAccessContext(departmentId: null));

        // Act
        var result = await service.GetAllAsync();

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetByIdAsync_OwnDepartment_ReturnsRequisition()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var own = await app.CreateDraftAsync();

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.GetByIdAsync(own.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(own.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.GetByIdAsync(other.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_GlobalRead_ReturnsOtherDepartmentRequisition()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContext(
                app.DepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act
        var result = await service.GetByIdAsync(other.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(other.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_MissingAccessContext_ReturnsNull()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var own = await app.CreateDraftAsync();

        var service = app.CreateService(accessContext: null);

        // Act
        var result = await service.GetByIdAsync(own.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_NullDepartmentWithoutGlobalRead_ReturnsNull()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var own = await app.CreateDraftAsync();

        var service = app.CreateService(
            CreateAccessContext(departmentId: null));

        // Act
        var result = await service.GetByIdAsync(own.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task ChangeReceivedByAsync_OtherDepartment_ReturnsNullAndDoesNotChangeRecord()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.ChangeReceivedByAsync(
            other.Id,
            new UpdateRequisitionReceivedByRequest(app.ReceivingEmployeeId));

        // Assert
        Assert.Null(result);

        var stored = await ReadRequisitionAsync(app, other.Id);
        Assert.Null(stored.ReceivedByEmployeeId);
    }

    [Fact]
    public async Task AddItemAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.AddItemAsync(
            other.Id,
            new AddRequisitionItemRequest(
                Guid.NewGuid(),
                Guid.NewGuid(),
                1m,
                null));

        // Assert
        Assert.Null(result);

        var stored = await ReadRequisitionAsync(app, other.Id);
        Assert.Single(stored.Items);
    }

    [Fact]
    public async Task UpdateItemAsync_OtherDepartment_ReturnsNullAndDoesNotChangeRecord()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);
        var itemId = Assert.Single(other.Items).Id;

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.UpdateItemAsync(
            other.Id,
            itemId,
            new UpdateRequisitionItemRequest(99m, "Changed"));

        // Assert
        Assert.Null(result);

        var stored = await ReadRequisitionAsync(app, other.Id);
        Assert.Equal(5m, Assert.Single(stored.Items).QuantityRequested);
    }

    [Fact]
    public async Task RemoveItemAsync_OtherDepartment_ReturnsNullAndKeepsItem()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);
        var itemId = Assert.Single(other.Items).Id;

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.RemoveItemAsync(other.Id, itemId);

        // Assert
        Assert.Null(result);

        var stored = await ReadRequisitionAsync(app, other.Id);
        Assert.Single(stored.Items);
    }

    [Fact]
    public async Task SubmitAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.SubmitAsync(other.Id);

        // Assert
        Assert.Null(result);

        var stored = await ReadRequisitionAsync(app, other.Id);
        Assert.Equal(RequisitionStatus.Draft, stored.Status);
    }

    [Fact]
    public async Task CancelAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.CancelAsync(other.Id);

        // Assert
        Assert.Null(result);

        var stored = await ReadRequisitionAsync(app, other.Id);
        Assert.Equal(RequisitionStatus.Draft, stored.Status);
    }

    [Fact]
    public async Task ApproveAsync_OtherDepartment_IsAllowedForTrustedApprovalPath()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(
            app,
            OtherDepartmentId,
            RequisitionStatus.Submitted);

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act: an approver assigned by the workflow may belong to another
        // department. The Approvals module, not departmental visibility,
        // authorizes the decision.
        var result = await service.ApproveAsync(other.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Approved", result.Status);

        var stored = await ReadRequisitionAsync(app, other.Id);
        Assert.Equal(RequisitionStatus.Approved, stored.Status);
    }

    [Fact]
    public async Task RejectAsync_OtherDepartment_IsAllowedForTrustedApprovalPath()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(
            app,
            OtherDepartmentId,
            RequisitionStatus.Submitted);

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.RejectAsync(other.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Rejected", result.Status);

        var stored = await ReadRequisitionAsync(app, other.Id);
        Assert.Equal(RequisitionStatus.Rejected, stored.Status);
    }

    [Fact]
    public async Task GetByIdForIntegrationAsync_OtherDepartment_ReturnsRequisition()
    {
        // Arrange: the approval inbox/coordinator use the trusted integration
        // read, which is not department-scoped.
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.GetByIdForIntegrationAsync(other.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(other.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_AssignedApproverOtherDepartment_ReturnsRequisition()
    {
        // Arrange: an employee assigned to a step of a cross-department
        // requisition's approval may read that specific requisition.
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        app.Approvals.AssignedApprovers.Add((other.Id, Guid.NewGuid()));

        var assignedApproverId = app.Approvals.AssignedApprovers
            .First(pair => pair.RequisitionId == other.Id)
            .EmployeeId;

        var service = app.CreateService(
            CreateAccessContextWithEmployee(
                departmentId: Guid.NewGuid(), // different department
                employeeId: assignedApproverId));

        // Act
        var result = await service.GetByIdAsync(other.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(other.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_UnassignedEmployeeOtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContextWithEmployee(
                departmentId: Guid.NewGuid(), // different department
                employeeId: Guid.NewGuid())); // not assigned

        // Act
        var result = await service.GetByIdAsync(other.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_AssignedApproverDifferentRequisition_ReturnsNull()
    {
        // Arrange: assignment to one requisition does not grant access to
        // another requisition, even in the same department.
        await using var app = await RequisitionTestApp.CreateAsync();
        var own = await app.CreateDraftAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var assignedEmployeeId = Guid.NewGuid();
        app.Approvals.AssignedApprovers.Add((own.Id, assignedEmployeeId));

        var service = app.CreateService(
            CreateAccessContextWithEmployee(
                departmentId: Guid.NewGuid(), // different department
                employeeId: assignedEmployeeId));

        // Act: assigned to 'own' but trying to read 'other'
        var result = await service.GetByIdAsync(other.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_MissingContextButAssignedApprover_ReturnsNull()
    {
        // Arrange: missing access context always denies, even when assigned.
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var assignedEmployeeId = Guid.NewGuid();
        app.Approvals.AssignedApprovers.Add((other.Id, assignedEmployeeId));

        var service = app.CreateService(accessContext: null);

        // Act
        var result = await service.GetByIdAsync(other.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task FulfillAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(
            app,
            OtherDepartmentId,
            RequisitionStatus.Approved);

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.FulfillAsync(other.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task UpdateItemAsync_GlobalReadWithoutWriteScope_IsStillDenied()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);
        var itemId = Assert.Single(other.Items).Id;

        var service = app.CreateService(
            CreateAccessContext(
                app.DepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act
        var result = await service.UpdateItemAsync(
            other.Id,
            itemId,
            new UpdateRequisitionItemRequest(99m, "Changed"));

        // Assert
        Assert.Null(result);

        var stored = await ReadRequisitionAsync(app, other.Id);
        Assert.Equal(5m, Assert.Single(stored.Items).QuantityRequested);
    }

    [Fact]
    public async Task CancelAsync_GlobalReadWithoutWriteScope_IsStillDenied()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var other = await SeedRequisitionAsync(app, OtherDepartmentId);

        var service = app.CreateService(
            CreateAccessContext(
                app.DepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act
        var result = await service.CancelAsync(other.Id);

        // Assert
        Assert.Null(result);

        var stored = await ReadRequisitionAsync(app, other.Id);
        Assert.Equal(RequisitionStatus.Draft, stored.Status);
    }

    [Fact]
    public async Task CreateAsync_OwnDepartment_CreatesRequisition()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act
        var result = await service.CreateAsync(
            new CreateRequisitionRequest(
                app.DepartmentId,
                app.FiscalYearId,
                "Own department requisition"),
            app.RequesterId);

        // Assert
        Assert.Equal(app.DepartmentId, result.DepartmentId);
        Assert.Equal("Draft", result.Status);
    }

    [Fact]
    public async Task CreateAsync_OtherDepartment_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        var service = app.CreateService(
            CreateAccessContext(app.DepartmentId));

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.CreateAsync(
                new CreateRequisitionRequest(
                    OtherDepartmentId,
                    app.FiscalYearId,
                    "Other department requisition"),
                app.RequesterId));
    }

    [Fact]
    public async Task CreateAsync_GlobalReadWithoutWriteScope_IsStillDenied()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        var service = app.CreateService(
            CreateAccessContext(
                app.DepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.CreateAsync(
                new CreateRequisitionRequest(
                    OtherDepartmentId,
                    app.FiscalYearId,
                    "Other department requisition"),
                app.RequesterId));
    }

    [Fact]
    public async Task CreateAsync_MissingAccessContext_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        var service = app.CreateService(accessContext: null);

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.CreateAsync(
                new CreateRequisitionRequest(
                    app.DepartmentId,
                    app.FiscalYearId,
                    "Own department requisition"),
                app.RequesterId));
    }

    [Fact]
    public async Task CreateAsync_NullDepartmentWithoutGlobalRead_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        var service = app.CreateService(
            CreateAccessContext(departmentId: null));

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.CreateAsync(
                new CreateRequisitionRequest(
                    app.DepartmentId,
                    app.FiscalYearId,
                    "Own department requisition"),
                app.RequesterId));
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

    private static AccessContext CreateAccessContextWithEmployee(
        Guid? departmentId,
        Guid employeeId,
        params string[] permissions)
    {
        return new AccessContext(
            Guid.NewGuid(),
            employeeId,
            departmentId,
            permissions);
    }

    private static async Task<Requisition> SeedRequisitionAsync(
        RequisitionTestApp app,
        Guid departmentId,
        RequisitionStatus status = RequisitionStatus.Draft)
    {
        var sequence = await app.Db.Requisitions.CountAsync() + 1;

        var requisition = new Requisition(
            Guid.NewGuid(),
            departmentId,
            app.FiscalYearId,
            "Seeded requisition");

        requisition.AssignRequisitionNumber(
            $"CS-26-12-{sequence:D3}");

        requisition.AddItem(new RequisitionItem(
            requisition.Id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            5m,
            10m));

        switch (status)
        {
            case RequisitionStatus.Draft:
                break;

            case RequisitionStatus.Submitted:
                requisition.Submit();
                break;

            case RequisitionStatus.Approved:
                requisition.Submit();
                requisition.Approve();
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(status),
                    status,
                    "Unsupported status for this test.");
        }

        app.Db.Requisitions.Add(requisition);
        await app.Db.SaveChangesAsync();

        return requisition;
    }

    private static async Task<Requisition> ReadRequisitionAsync(
        RequisitionTestApp app,
        Guid id)
    {
        return await app.Db.Requisitions
            .Include(requisition => requisition.Items)
            .AsNoTracking()
            .SingleAsync(requisition => requisition.Id == id);
    }
}
