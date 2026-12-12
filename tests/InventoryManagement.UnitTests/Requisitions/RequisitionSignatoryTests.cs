using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace InventoryManagement.UnitTests.Requisitions;

public class RequisitionSignatoryTests
{
    [Fact]
    public async Task CreateAsync_UsesAuthenticatedEmployeeAsRequester()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        // Act
        var response = await app.Service.CreateAsync(
            new CreateRequisitionRequest(
                app.DepartmentId,
                app.FiscalYearId,
                "Office supplies"),
            app.RequesterId);

        // Assert
        Assert.Equal(app.RequesterId, response.RequestedByEmployeeId);
        Assert.NotNull(response.RequestedBy);
        Assert.Equal("EMP-001", response.RequestedBy!.EmployeeNumber);
        Assert.Equal("Maria Santos", response.RequestedBy.FullName);
    }

    [Fact]
    public async Task CreateAsync_KeepsDesignatedReceiverWhenValid()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        // Act
        var response = await app.CreateDraftAsync(app.ReceivingEmployeeId);

        // Assert
        Assert.Equal(app.ReceivingEmployeeId, response.ReceivedByEmployeeId);
        Assert.NotNull(response.ReceivedBy);
        Assert.Equal("Juan Dela Cruz", response.ReceivedBy!.FullName);
    }

    [Fact]
    public async Task CreateAsync_LeavesReceiverEmptyWhenNotDesignated()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        // Act
        var response = await app.CreateDraftAsync();

        // Assert
        Assert.Null(response.ReceivedByEmployeeId);
        Assert.Null(response.ReceivedBy);
    }

    [Fact]
    public async Task CreateAsync_RejectsReceiverFromAnotherDepartment()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        var otherDepartmentId = app.Organization.AddDepartment(
            "RC-002", "Finance");
        var otherEmployeeId = app.Organization.AddEmployee(
            otherDepartmentId, "EMP-100", "Pedro", "Cruz");

        // Act + Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.CreateDraftAsync(otherEmployeeId));

        Assert.Contains("requesting department", exception.Message);
    }

    [Fact]
    public async Task CreateAsync_RejectsInactiveReceiver()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        var inactiveEmployeeId = app.Organization.AddEmployee(
            app.DepartmentId,
            "EMP-101",
            "Liza",
            "Ramos",
            isActive: false);

        // Act + Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.CreateDraftAsync(inactiveEmployeeId));

        Assert.Contains("inactive", exception.Message);
    }

    [Fact]
    public async Task CreateAsync_RejectsUnknownReceiver()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        // Act + Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.CreateDraftAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task ChangeReceivedByAsync_UpdatesAndClearsDesignation()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var created = await app.CreateDraftAsync();

        // Act - assign
        var assigned = await app.Service.ChangeReceivedByAsync(
            created.Id,
            new UpdateRequisitionReceivedByRequest(app.ReceivingEmployeeId));

        // Act - clear
        var cleared = await app.Service.ChangeReceivedByAsync(
            created.Id,
            new UpdateRequisitionReceivedByRequest(null));

        // Assert
        Assert.NotNull(assigned);
        Assert.Equal(app.ReceivingEmployeeId, assigned!.ReceivedByEmployeeId);

        Assert.NotNull(cleared);
        Assert.Null(cleared!.ReceivedByEmployeeId);
        Assert.Null(cleared.ReceivedBy);
    }

    [Fact]
    public void ChangeReceivedBy_IsRejectedAfterApproval()
    {
        // Arrange
        var requisition = new Requisition(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Locked signatories.");

        requisition.AssignRequisitionNumber("CS-26-12-001");
        requisition.AddItem(new RequisitionItem(
            requisition.Id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            1m,
            10m));

        requisition.Submit();
        requisition.Approve();

        // Act + Assert
        Assert.Throws<InvalidOperationException>(
            () => requisition.ChangeReceivedBy(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetByIdAsync_IncludesResponsibilityCenterAndFiscalYear()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var created = await app.CreateDraftAsync();

        // Act
        var response = await app.Service.GetByIdAsync(created.Id);

        // Assert
        Assert.NotNull(response);
        Assert.NotNull(response!.Department);
        Assert.Equal("RC-001", response.Department!.Code);
        Assert.Equal("Administration", response.Department.Name);
        Assert.Equal("RC-001", response.ResponsibilityCenterCode);

        Assert.NotNull(response.FiscalYear);
        Assert.Equal("2026", response.FiscalYear!.Code);
        Assert.Equal("Fiscal Year 2026", response.FiscalYear.Name);
    }

    [Fact]
    public async Task GetByIdAsync_UsesFinalApproverAsApprovedBy()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var created = await app.CreateDraftAsync();

        var approverId = app.Organization.AddEmployee(
            app.DepartmentId, "EMP-900", "Ana", "Reyes");
        var approvedAtUtc = DateTime.UtcNow;

        app.Approvals.Summaries[created.Id] = new RequisitionApprovalSummary(
            created.Id,
            IsCompleted: true,
            IsRejected: false,
            CurrentApproverEmployeeId: null,
            ApprovedByEmployeeId: approverId,
            ApprovedAtUtc: approvedAtUtc);

        // Act
        var response = await app.Service.GetByIdAsync(created.Id);

        // Assert
        Assert.NotNull(response);
        Assert.NotNull(response!.Approval);
        Assert.True(response.Approval!.IsCompleted);
        Assert.Equal(approverId, response.Approval.ApprovedByEmployeeId);
        Assert.Equal(approvedAtUtc, response.Approval.ApprovedAtUtc);
        Assert.NotNull(response.Approval.ApprovedBy);
        Assert.Equal("Ana Reyes", response.Approval.ApprovedBy!.FullName);
    }

    [Fact]
    public async Task GetByIdAsync_DoesNotInferIssuedBy()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var created = await app.CreateDraftAsync();

        // Act
        var response = await app.Service.GetByIdAsync(created.Id);

        // Assert - the approval workflow has no issuer designation, so the
        // backend must not guess one.
        Assert.NotNull(response);
        Assert.Null(response!.IssuedBy);
    }
}
