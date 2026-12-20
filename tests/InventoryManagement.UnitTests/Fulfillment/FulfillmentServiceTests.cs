using BuildingBlocks.Application.Security;
using Fulfillment.Application.Contracts;
using Fulfillment.Application.DTOs;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Services;
using Fulfillment.Domain.Enums;
using Fulfillment.Infrastructure.Persistence;
using Fulfillment.Infrastructure.Persistence.Repositories;
using InventoryManagement.UnitTests.Notifications;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.FulfillmentTests;

public class FulfillmentServiceTests
{
    [Fact]
    public async Task Queue_IncludesOnlyFullyApprovedRequisitions_OrderedByFinalApproval()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();

        var newer = app.AddRequisition(
            "CS-26-12-001",
            app.RequestingDepartmentId,
            app.RequesterId,
            approvedAtUtc: new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));

        var older = app.AddRequisition(
            "CS-26-12-002",
            app.SecondDepartmentId,
            app.SecondRequesterId,
            approvedAtUtc: new DateTime(2026, 12, 9, 8, 0, 0, DateTimeKind.Utc));

        app.AddRequisition(
            "CS-26-12-003",
            app.RequestingDepartmentId,
            app.RequesterId,
            approvedAtUtc: null,
            approvalCompleted: false);

        var service = app.CreateService(app.ProcessingAccessContext);

        var queue = (await service.GetQueueAsync()).ToArray();

        Assert.Equal(2, queue.Length);
        Assert.Equal(older.RequisitionId, queue[0].RequisitionId);
        Assert.Equal(newer.RequisitionId, queue[1].RequisitionId);
        Assert.All(queue, row => Assert.Equal("Pending", row.FulfillmentStatus));
    }

    [Fact]
    public async Task Queue_NonProcessingEmployee_IsDenied()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        app.AddRequisition("CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);

        var service = app.CreateService(app.RequestingAccessContext);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetQueueAsync());
    }

    [Fact]
    public async Task Accept_CreatesRecord_AndPreventsDuplicateAndUnauthorizedAcceptance()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);

        var processingService = app.CreateService(app.ProcessingAccessContext);
        var requestingService = app.CreateService(app.RequestingAccessContext);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => requestingService.AcceptAsync(requisition.RequisitionId, app.RequesterId));

        var accepted = await processingService.AcceptAsync(
            requisition.RequisitionId,
            app.ProcessingEmployeeId);

        Assert.Equal("Accepted", accepted.FulfillmentStatus);
        Assert.Equal(app.ProcessingEmployeeId, accepted.AcceptedByEmployeeId);
        Assert.NotEqual(default, accepted.AcceptedAtUtc);
        Assert.True(app.IssuanceGateway.CallCount == 0);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => processingService.AcceptAsync(
                requisition.RequisitionId,
                app.ProcessingEmployeeId));
    }

    [Fact]
    public async Task Accept_GlobalAccessEmployee_NotInProcessingDepartment_IsAllowed()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);

        var service = app.CreateService(app.GlobalAccessContext);

        var accepted = await service.AcceptAsync(
            requisition.RequisitionId,
            app.RequesterId);

        Assert.Equal("Accepted", accepted.FulfillmentStatus);
        Assert.Equal(app.RequesterId, accepted.AcceptedByEmployeeId);
    }

    [Fact]
    public async Task Receive_GlobalAccessEmployee_NotInRequestingDepartment_IsAllowed()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var processingService = app.CreateService(app.ProcessingAccessContext);
        var accepted = await processingService.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);

        app.Inventory.SetAvailableAt(app.LocationId, 10m);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await processingService.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 10m },
            app.ProcessingEmployeeId);

        await processingService.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 10m
            },
            app.ProcessingEmployeeId);

        await processingService.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 10m
                }]
            },
            app.ProcessingEmployeeId);

        await processingService.VerifyAsync(
            accepted.FulfillmentId, new VerifyFulfillmentRequest(), app.ProcessingEmployeeId);

        await processingService.IssueAsync(
            accepted.FulfillmentId,
            new IssueFulfillmentRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new IssueFulfillmentItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityIssued = 10m
                }]
            },
            app.ProcessingEmployeeId);

        var source = app.CreateReceivingSource(requisition, accepted.FulfillmentId);
        var globalService = app.CreateReceivingService(app.GlobalAccessContext, source);
        var received = await globalService.ReceiveAsync(source.Delivery.Id,
            new ReceiveDeliveryRequest(Guid.NewGuid(), app.RequesterId, [new(source.Delivery.Items[0].Id, 10m)], null),
            CancellationToken.None);

        Assert.Equal("Received", received.Delivery.Status);
        var fulfillment = await processingService.GetByIdAsync(accepted.FulfillmentId);
        Assert.Equal("Completed", fulfillment!.FulfillmentStatus);
    }

    [Fact]
    public async Task Prepare_PartialPreparation_TracksQuantities_AndDoesNotDeductStock()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);

        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 10m },
            app.ProcessingEmployeeId);

        // Approved is 10 PCS, only 6 PCS available at the selected location.
        var prepared = await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m
            },
            app.ProcessingEmployeeId);

        var item = Assert.Single(prepared.Items);
        Assert.Equal(10m, item.ApprovedQuantity);
        Assert.Equal(6m, item.PreparedQuantity);
        Assert.Equal(0m, item.IssuedQuantity);
        Assert.Equal(4m, item.RemainingToPrepareQuantity);
        Assert.Equal(10m, item.OutstandingQuantity);
        Assert.Equal("PartiallyPrepared", prepared.FulfillmentStatus);
        Assert.Contains(prepared.Events, evt => evt.EventType == "StockShortageIdentified");
        Assert.Equal(0, app.IssuanceGateway.CallCount);
        Assert.Equal(6m, app.Inventory.AvailableAt(app.LocationId));

        // Preparation cannot exceed available stock.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.PrepareAsync(
                accepted.FulfillmentId,
                requisition.Items.Single().RequisitionItemId,
                new PrepareFulfillmentItemRequest
                {
                    WarehouseId = app.WarehouseId,
                    StorageLocationId = app.LocationId,
                    Quantity = 5m
                },
                app.ProcessingEmployeeId));

        // Preparation cannot exceed the remaining approved quantity.
        app.Inventory.SetAvailableAt(app.LocationId, 100m);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.PrepareAsync(
                accepted.FulfillmentId,
                requisition.Items.Single().RequisitionItemId,
                new PrepareFulfillmentItemRequest
                {
                    WarehouseId = app.WarehouseId,
                    StorageLocationId = app.LocationId,
                    Quantity = 5m
                },
                app.ProcessingEmployeeId));
    }

    [Fact]
    public async Task Prepare_ValidatesWarehouseAndStorageLocation()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);

        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 10m },
            app.ProcessingEmployeeId);

        // Location belongs to another warehouse.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.PrepareAsync(
                accepted.FulfillmentId,
                requisition.Items.Single().RequisitionItemId,
                new PrepareFulfillmentItemRequest
                {
                    WarehouseId = app.WarehouseId,
                    StorageLocationId = app.OtherLocationId,
                    Quantity = 1m
                },
                app.ProcessingEmployeeId));

        // Inactive warehouse.
        app.Inventory.Warehouses[app.WarehouseId] =
            app.Inventory.Warehouses[app.WarehouseId] with { IsActive = false };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.PrepareAsync(
                accepted.FulfillmentId,
                requisition.Items.Single().RequisitionItemId,
                new PrepareFulfillmentItemRequest
                {
                    WarehouseId = app.WarehouseId,
                    StorageLocationId = app.LocationId,
                    Quantity = 1m
                },
                app.ProcessingEmployeeId));
    }

    [Fact]
    public async Task Prepare_UnauthorizedEmployee_IsDenied()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);

        var requestingService = app.CreateService(app.RequestingAccessContext);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => requestingService.PrepareAsync(
                accepted.FulfillmentId,
                requisition.Items.Single().RequisitionItemId,
                new PrepareFulfillmentItemRequest
                {
                    WarehouseId = app.WarehouseId,
                    StorageLocationId = app.LocationId,
                    Quantity = 1m
                },
                app.RequesterId));
    }

    [Fact]
    public async Task Issue_RequiresVerification_ThenIssuesOnlyActualQuantity_AndIsIdempotent()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);

        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 10m },
            app.ProcessingEmployeeId);

        await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m
            },
            app.ProcessingEmployeeId);

        await service.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 6m
                }]
            },
            app.ProcessingEmployeeId);

        var requestId = Guid.NewGuid();
        var request = new IssueFulfillmentRequest
        {
            RequestId = requestId,
            Items = [new IssueFulfillmentItemRequest
            {
                RequisitionItemId = requisition.Items.Single().RequisitionItemId,
                QuantityIssued = 6m
            }]
        };

        // Without verification, issuance is rejected.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.IssueAsync(
                accepted.FulfillmentId, request, app.ProcessingEmployeeId));

        var verified = await service.VerifyAsync(
            accepted.FulfillmentId, new VerifyFulfillmentRequest(), app.ProcessingEmployeeId);
        Assert.True(verified.IsVerified);

        var issued = await service.IssueAsync(
            accepted.FulfillmentId, request, app.ProcessingEmployeeId);

        var item = Assert.Single(issued.Items);
        Assert.Equal(6m, item.IssuedQuantity);
        Assert.Equal(0m, item.PreparedNotIssuedQuantity);
        Assert.Equal(4m, item.OutstandingQuantity);
        Assert.Equal("PartiallyReleased", issued.FulfillmentStatus);
        Assert.Single(issued.Issuances);
        Assert.Equal(1, app.IssuanceGateway.CallCount);

        // Replaying the same request does not issue or deduct again.
        var replayed = await service.IssueAsync(
            accepted.FulfillmentId, request, app.ProcessingEmployeeId);
        Assert.Equal(6m, Assert.Single(replayed.Items).IssuedQuantity);
        Assert.Equal(1, app.IssuanceGateway.CallCount);
        Assert.Single(replayed.Issuances);
    }

    [Fact]
    public async Task Receive_UnauthorizedDepartment_IsDenied_AndPartialThenFullReceivingCompletes()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var processingService = app.CreateService(app.ProcessingAccessContext);
        var accepted = await processingService.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);

        app.Inventory.SetAvailableAt(app.LocationId, 10m);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await processingService.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 10m },
            app.ProcessingEmployeeId);

        await processingService.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 10m
            },
            app.ProcessingEmployeeId);

        await processingService.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 10m
                }]
            },
            app.ProcessingEmployeeId);

        await processingService.VerifyAsync(
            accepted.FulfillmentId, new VerifyFulfillmentRequest(), app.ProcessingEmployeeId);

        await processingService.IssueAsync(
            accepted.FulfillmentId,
            new IssueFulfillmentRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new IssueFulfillmentItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityIssued = 10m
                }]
            },
            app.ProcessingEmployeeId);

        var source = app.CreateReceivingSource(requisition, accepted.FulfillmentId);
        var deliveryId = source.Delivery.Id;
        var deliveryItemId = source.Delivery.Items[0].Id;
        var processing = app.CreateReceivingService(app.ProcessingAccessContext, source);
        var request = new ReceiveDeliveryRequest(Guid.NewGuid(), app.RequesterId, [new(deliveryItemId, 4m)], "First batch");

        foreach (var denied in new[] { app.SecondDepartmentAccessContext, app.RequestingAccessContext,
                     new AccessContext(Guid.NewGuid(), app.RequesterId, app.RequestingDepartmentId,
                         [AccessPermissions.DataGlobalRead, "fulfillment.read", "fulfillment.receive"]) })
        {
            var service = app.CreateReceivingService(denied, source);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                service.ReceiveAsync(deliveryId, request, CancellationToken.None));
        }

        source.Delivery = source.Delivery with { IsDispatched = false };
        await Assert.ThrowsAsync<FulfillmentConflictException>(() => processing.ReceiveAsync(
            deliveryId, request, CancellationToken.None));
        source.Delivery = source.Delivery with { IsDispatched = true };

        await Assert.ThrowsAsync<FulfillmentConflictException>(() => processing.ReceiveAsync(deliveryId,
            request with { Items = [new(deliveryItemId, 11m)] }, CancellationToken.None));

        var partial = await processing.ReceiveAsync(deliveryId, request, CancellationToken.None);
        Assert.Equal("PartiallyReceived", partial.Delivery.Status);
        Assert.Equal(6m, Assert.Single(partial.Items).RemainingQuantity);
        var receipt = Assert.Single(partial.Receipts);
        Assert.Equal(app.ProcessingEmployeeId, receipt.RecordedByEmployeeId);
        Assert.Equal(app.RequesterId, receipt.ReceivedByEmployeeId);
        Assert.Equal(app.RequestingDepartmentId, receipt.ReceiverDepartmentId);
        Assert.Equal(receipt.Id, Assert.Single((await processing.ReceiveAsync(deliveryId, request,
            CancellationToken.None)).Receipts).Id);
        await Assert.ThrowsAsync<FulfillmentConflictException>(() => processing.ReceiveAsync(deliveryId,
            request with { Remarks = "Conflicting retry" }, CancellationToken.None));

        var reported = await processing.RecordExceptionAsync(deliveryId,
            new RecordReceivingExceptionRequest(Guid.NewGuid(), deliveryItemId, "MissingQuantity", 6m, "Second batch late"),
            CancellationToken.None);
        var exception = Assert.Single(reported.Exceptions);
        Assert.Equal("Open", exception.Status);

        var requester = app.CreateReceivingService(
            new AccessContext(Guid.NewGuid(), app.RequesterId, app.RequestingDepartmentId, ["requisitions.read"]), source);
        var confirmation = new ConfirmRequisitionReceiptRequest(Guid.NewGuid(), [new(deliveryItemId, 6m)]);
        var package = Assert.Single(await requester.GetRequisitionDeliveriesAsync(requisition.RequisitionId, default));
        Assert.True(package.CanConfirm);
        Assert.Equal(6m, Assert.Single(package.Items).RemainingQuantity);
        var colleagueId = app.Organization.AddEmployee(app.RequestingDepartmentId, "RC-002", "Robin", "Reyes");
        var colleague = app.CreateReceivingService(
            new AccessContext(Guid.NewGuid(), colleagueId, app.RequestingDepartmentId, ["requisitions.read"]), source);
        Assert.True(Assert.Single(await colleague.GetRequisitionDeliveriesAsync(requisition.RequisitionId, default)).CanConfirm);
        var withoutPermission = app.CreateReceivingService(
            new AccessContext(Guid.NewGuid(), colleagueId, app.RequestingDepartmentId, []), source);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => withoutPermission.ConfirmRequisitionReceiptAsync(
            requisition.RequisitionId, deliveryId, confirmation, default));
        var otherDepartment = app.CreateReceivingService(
            new AccessContext(Guid.NewGuid(), app.SecondRequesterId, app.SecondDepartmentId,
                [AccessPermissions.DataGlobalRead, "requisitions.read"]), source);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => otherDepartment.ConfirmRequisitionReceiptAsync(
            requisition.RequisitionId, deliveryId, confirmation, default));
        var staleDepartment = app.CreateReceivingService(
            new AccessContext(Guid.NewGuid(), app.SecondRequesterId, app.RequestingDepartmentId, ["requisitions.read"]), source);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => staleDepartment.ConfirmRequisitionReceiptAsync(
            requisition.RequisitionId, deliveryId, confirmation, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => requester.ConfirmRequisitionReceiptAsync(
            requisition.RequisitionId, Guid.NewGuid(), confirmation, default));
        await Assert.ThrowsAsync<FulfillmentConflictException>(() => requester.ConfirmRequisitionReceiptAsync(
            requisition.RequisitionId, deliveryId, confirmation with { Items = [new(deliveryItemId, 7m)] }, default));
        await colleague.ConfirmRequisitionReceiptAsync(requisition.RequisitionId, deliveryId, confirmation, default);
        await colleague.ConfirmRequisitionReceiptAsync(requisition.RequisitionId, deliveryId, confirmation, default);
        var complete = await processing.GetByIdAsync(deliveryId, default);
        Assert.Equal("Received", complete.Delivery.Status);
        Assert.False(Assert.Single(await requester.GetRequisitionDeliveriesAsync(requisition.RequisitionId, default)).CanConfirm);
        Assert.Equal(2, complete.Receipts.Count);
        var colleagueReceipt = Assert.Single(complete.Receipts, item => item.RecordedByEmployeeId == colleagueId);
        Assert.Equal(colleagueId, colleagueReceipt.ReceivedByEmployeeId);
        Assert.Equal("Robin Reyes", colleagueReceipt.ReceiverName);
        Assert.Equal(app.RequestingDepartmentId, colleagueReceipt.ReceiverDepartmentId);
        Assert.Equal("PartiallyReceived", (await processingService.GetByIdAsync(accepted.FulfillmentId))!.FulfillmentStatus);

        var reviewed = await processing.ReviewExceptionAsync(deliveryId, exception.Id,
            new ReviewReceivingExceptionRequest(Guid.NewGuid()), CancellationToken.None);
        Assert.Equal("UnderReview", Assert.Single(reviewed.Exceptions).Status);
        var resolve = new ResolveReceivingExceptionRequest(Guid.NewGuid(), "Verified second batch", "Received missing items", null);
        var resolved = await processing.ResolveExceptionAsync(deliveryId, exception.Id, resolve, CancellationToken.None);
        Assert.Equal("Resolved", Assert.Single(resolved.Exceptions).Status);
        var fulfillment = await processingService.GetByIdAsync(accepted.FulfillmentId);
        Assert.Equal("Completed", fulfillment!.FulfillmentStatus);
        Assert.Contains(fulfillment.Events, evt => evt.EventType == "FulfillmentCompleted");
        await Assert.ThrowsAsync<FulfillmentConflictException>(() => processing.ResolveExceptionAsync(deliveryId, exception.Id,
            resolve with { RequestId = Guid.NewGuid() }, CancellationToken.None));

        var returnRequest = new RecordDeliveryReturnRequest(Guid.NewGuid(), deliveryItemId, 3m, "Returned to storage", null, false);
        var returned = await processing.ReturnAsync(deliveryId, returnRequest, CancellationToken.None);
        Assert.Null(Assert.Single(returned.Returns).WarehouseReturnId);
        Assert.Equal(0, source.StockReceipts);
        Assert.Equal(Assert.Single(returned.Returns).Id,
            Assert.Single((await processing.ReturnAsync(deliveryId, returnRequest, CancellationToken.None)).Returns).Id);
        await Assert.ThrowsAsync<FulfillmentConflictException>(() => processing.ReturnAsync(deliveryId,
            returnRequest with { RequestId = Guid.NewGuid(), Quantity = 8m }, CancellationToken.None));

        returned = await processing.ReturnAsync(deliveryId, returnRequest with
        {
            RequestId = Guid.NewGuid(), StorageLocationId = app.LocationId, RestoreStock = true
        }, CancellationToken.None);
        Assert.Contains(returned.Returns, entry => entry.WarehouseReturnNumber == "RTR-TEST-001");
        Assert.Equal(1, source.StockReceipts);
    }

    [Fact]
    public async Task Queue_GlobalAccess_IsAllowed()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);

        var service = app.CreateService(app.GlobalAccessContext);

        var queue = await service.GetQueueAsync();

        var row = Assert.Single(queue);
        Assert.Equal(requisition.RequisitionId, row.RequisitionId);
    }

    [Fact]
    public async Task Dashboard_ProcessingDepartment_ReturnsOperationalStatisticsOnly()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var first = app.AddRequisition(
            "CS-26-12-001",
            app.RequestingDepartmentId,
            app.RequesterId,
            approvedAtUtc: new DateTime(2026, 12, 9, 8, 0, 0, DateTimeKind.Utc));
        var second = app.AddRequisition(
            "CS-26-12-002",
            app.SecondDepartmentId,
            app.SecondRequesterId,
            approvedAtUtc: new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));
        app.AddRequisition(
            "CS-26-12-003",
            app.RequestingDepartmentId,
            app.RequesterId,
            approvedAtUtc: null,
            approvalCompleted: false);

        var processingService = app.CreateService(app.ProcessingAccessContext);
        await processingService.AcceptAsync(
            first.RequisitionId,
            app.ProcessingEmployeeId);

        app.AddDelivery(
            first.RequisitionId,
            "DEL-001",
            "Preparing",
            new DateTime(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc));
        app.AddDelivery(
            second.RequisitionId,
            "DEL-002",
            "ReadyForDispatch",
            new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc));
        app.AddDelivery(
            second.RequisitionId,
            "DEL-003",
            "Dispatched",
            new DateTime(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc),
            dispatchedAtUtc: new DateTime(2026, 12, 11, 11, 0, 0, DateTimeKind.Utc));

        var dashboard = await processingService.GetDashboardAsync();

        Assert.Equal("ProcessingDepartment", dashboard.AccessScope);
        Assert.Equal(app.ProcessingDepartmentId, dashboard.DepartmentId);
        Assert.Empty(dashboard.Requisitions);
        Assert.Empty(dashboard.Deliveries);

        var operations = Assert.IsType<FulfillmentDashboardOperationsResponse>(
            dashboard.Operations);
        Assert.Equal(1, operations.PendingAcceptance);
        Assert.Equal(1, operations.InProgress);
        Assert.Equal(0, operations.OnHold);
        Assert.Equal(1, operations.PreparingDeliveries);
        Assert.Equal(1, operations.ReadyForDispatchDeliveries);
        Assert.Equal(1, operations.DispatchedDeliveries);

        Assert.Equal(2, dashboard.Summary.OpenRequisitions);
        Assert.Equal(0, dashboard.Summary.CompletedRequisitions);
        Assert.Equal(2, dashboard.Summary.OpenDeliveries);
        Assert.Equal(1, dashboard.Summary.DispatchedDeliveries);
    }

    [Fact]
    public async Task Dashboard_GlobalAccess_ReturnsGlobalOperationalStatistics()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var first = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        app.AddRequisition(
            "CS-26-12-002", app.SecondDepartmentId, app.SecondRequesterId);

        var processingService = app.CreateService(app.ProcessingAccessContext);
        await processingService.AcceptAsync(
            first.RequisitionId,
            app.ProcessingEmployeeId);

        var globalService = app.CreateService(app.GlobalAccessContext);
        var dashboard = await globalService.GetDashboardAsync();

        Assert.Equal("Global", dashboard.AccessScope);
        Assert.Null(dashboard.DepartmentId);
        Assert.Empty(dashboard.Requisitions);
        Assert.Empty(dashboard.Deliveries);

        var operations = Assert.IsType<FulfillmentDashboardOperationsResponse>(
            dashboard.Operations);
        Assert.Equal(1, operations.PendingAcceptance);
        Assert.Equal(1, operations.InProgress);
        Assert.Equal(2, dashboard.Summary.OpenRequisitions);
    }

    [Fact]
    public async Task Dashboard_RequestingDepartment_ReturnsOnlyOwnProgressAndHidesOperations()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var ownAccepted = app.AddRequisition(
            "CS-26-12-001",
            app.RequestingDepartmentId,
            app.RequesterId,
            approvedAtUtc: new DateTime(2026, 12, 9, 8, 0, 0, DateTimeKind.Utc));
        var ownPending = app.AddRequisition(
            "CS-26-12-002",
            app.RequestingDepartmentId,
            app.RequesterId,
            approvedAtUtc: new DateTime(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc));
        var otherDepartment = app.AddRequisition(
            "CS-26-12-003",
            app.SecondDepartmentId,
            app.SecondRequesterId,
            approvedAtUtc: new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));

        var processingService = app.CreateService(app.ProcessingAccessContext);
        await processingService.AcceptAsync(
            ownAccepted.RequisitionId,
            app.ProcessingEmployeeId);
        await processingService.AcceptAsync(
            otherDepartment.RequisitionId,
            app.ProcessingEmployeeId);

        app.AddDelivery(
            ownAccepted.RequisitionId,
            "DEL-OWN-001",
            "Preparing",
            new DateTime(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc));
        app.AddDelivery(
            ownAccepted.RequisitionId,
            "DEL-OWN-002",
            "Dispatched",
            new DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc),
            dispatchedAtUtc: new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc));
        app.AddDelivery(
            otherDepartment.RequisitionId,
            "DEL-OTHER-001",
            "Preparing",
            new DateTime(2026, 12, 12, 11, 0, 0, DateTimeKind.Utc));

        var requestingService = app.CreateService(app.RequestingAccessContext);
        var expectedInventory = new FulfillmentDashboardInventoryResponse(
            TotalItems: 12,
            TotalStockBalances: 9,
            LowStockItems: 2,
            OutOfStockItems: 1,
            TotalQuantityOnHand: 45m,
            RecentStockMovements: [],
            RecentRequisitions:
            [
                new FulfillmentDashboardRequisitionActivityResponse(
                    ownAccepted.RequisitionId,
                    ownAccepted.RequisitionNumber,
                    "Accounting",
                    "Approved",
                    ownAccepted.RequestedAtUtc,
                    1,
                    "Office supplies")
            ]);
        app.DashboardInventory.Response = expectedInventory;

        var dashboard = await requestingService.GetDashboardAsync();

        Assert.Equal("RequestingDepartment", dashboard.AccessScope);
        Assert.Equal(app.RequestingDepartmentId, dashboard.DepartmentId);
        Assert.Null(dashboard.Operations);
        Assert.Equal(1, app.DashboardInventory.CallCount);
        Assert.Equal(
            app.RequestingDepartmentId,
            app.DashboardInventory.LastRequestingDepartmentId);
        Assert.Same(expectedInventory, dashboard.Inventory);

        Assert.Equal(2, dashboard.Requisitions.Count);
        Assert.DoesNotContain(
            dashboard.Requisitions,
            row => row.RequisitionId == otherDepartment.RequisitionId);
        Assert.Contains(
            dashboard.Requisitions,
            row => row.RequisitionId == ownAccepted.RequisitionId &&
                   row.FulfillmentStatus == "Accepted");
        Assert.Contains(
            dashboard.Requisitions,
            row => row.RequisitionId == ownPending.RequisitionId &&
                   row.FulfillmentStatus == "Pending");

        Assert.Equal(2, dashboard.Deliveries.Count);
        Assert.All(
            dashboard.Deliveries,
            row => Assert.Equal(ownAccepted.RequisitionId, row.RequisitionId));
        Assert.DoesNotContain(
            dashboard.Deliveries,
            row => row.DeliveryNumber == "DEL-OTHER-001");

        Assert.Equal(2, dashboard.Summary.OpenRequisitions);
        Assert.Equal(0, dashboard.Summary.CompletedRequisitions);
        Assert.Equal(1, dashboard.Summary.OpenDeliveries);
        Assert.Equal(1, dashboard.Summary.DispatchedDeliveries);
    }

    [Fact]
    public async Task Dashboard_ProcessingDepartment_UsesGlobalInventoryProjection()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var expected = new FulfillmentDashboardInventoryResponse(
            TotalItems: 12,
            TotalStockBalances: 9,
            LowStockItems: 2,
            OutOfStockItems: 1,
            TotalQuantityOnHand: 45m,
            RecentStockMovements:
            [
                new FulfillmentDashboardStockMovementResponse(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    "ITEM-001",
                    "Ballpen",
                    "StockOut",
                    5m,
                    10m,
                    5m,
                    "ISS-202612-0001",
                    "Warehouse issuance ISS-202612-0001 for RIS CS-26-12-001",
                    "A-01",
                    "Aisle 1",
                    Guid.NewGuid(),
                    "CS-26-12-001",
                    DateTime.UtcNow)
            ],
            RecentRequisitions:
            [
                new FulfillmentDashboardRequisitionActivityResponse(
                    Guid.NewGuid(),
                    "CS-26-12-001",
                    "Accounting",
                    "Approved",
                    DateTime.UtcNow,
                    1,
                    "Office supplies")
            ]);
        app.DashboardInventory.Response = expected;

        var service = app.CreateService(app.ProcessingAccessContext);
        var dashboard = await service.GetDashboardAsync();

        Assert.Equal(1, app.DashboardInventory.CallCount);
        Assert.Null(app.DashboardInventory.LastRequestingDepartmentId);
        Assert.Same(expected, dashboard.Inventory);
    }

    [Fact]
    public async Task Dashboard_MissingDepartment_IsDenied()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var service = app.CreateService(
            new AccessContext(
                Guid.NewGuid(),
                app.RequesterId,
                null,
                []));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetDashboardAsync());
    }

    [Fact]
    public async Task Dashboard_ProcessingDepartment_ReportsPreparationIssuanceReceivingAndActivity()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        app.Inventory.SetAvailableAt(app.LocationId, 10m);
        var processing = app.CreateService(app.ProcessingAccessContext);

        var acceptedOnly = app.AddRequisition(
            "CS-26-12-101", app.RequestingDepartmentId, app.RequesterId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-2));
        await processing.AcceptAsync(
            acceptedOnly.RequisitionId, app.ProcessingEmployeeId);

        var awaitingVerification = app.AddRequisition(
            "CS-26-12-102", app.SecondDepartmentId, app.SecondRequesterId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-2));
        var awaitingVerificationAccepted = await processing.AcceptAsync(
            awaitingVerification.RequisitionId, app.ProcessingEmployeeId);
        await PrepareAndPackAsync(
            processing, app, awaitingVerification,
            awaitingVerificationAccepted.FulfillmentId, 10m);

        var readyForIssuance = app.AddRequisition(
            "CS-26-12-103", app.RequestingDepartmentId, app.RequesterId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-2));
        var readyForIssuanceAccepted = await processing.AcceptAsync(
            readyForIssuance.RequisitionId, app.ProcessingEmployeeId);
        await PrepareAndPackAsync(
            processing, app, readyForIssuance,
            readyForIssuanceAccepted.FulfillmentId, 10m);
        await processing.VerifyAsync(
            readyForIssuanceAccepted.FulfillmentId,
            new VerifyFulfillmentRequest(),
            app.ProcessingEmployeeId);

        var beingPrepared = app.AddRequisition(
            "CS-26-12-104", app.RequestingDepartmentId, app.RequesterId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-2));
        var beingPreparedAccepted = await processing.AcceptAsync(
            beingPrepared.RequisitionId, app.ProcessingEmployeeId);
        var beingPreparedItemId = beingPrepared.Items.Single().RequisitionItemId;
        await processing.AllocateAsync(
            beingPreparedAccepted.FulfillmentId,
            beingPreparedItemId,
            new AllocateFulfillmentItemRequest { Quantity = 10m },
            app.ProcessingEmployeeId);
        await processing.PrepareAsync(
            beingPreparedAccepted.FulfillmentId,
            beingPreparedItemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 4m
            },
            app.ProcessingEmployeeId);

        var partiallyReceived = app.AddRequisition(
            "CS-26-12-105", app.SecondDepartmentId, app.SecondRequesterId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-2));
        var partiallyReceivedAccepted = await processing.AcceptAsync(
            partiallyReceived.RequisitionId, app.ProcessingEmployeeId);
        await PrepareAndPackAsync(
            processing, app, partiallyReceived,
            partiallyReceivedAccepted.FulfillmentId, 10m);
        await VerifyAndIssueAsync(
            processing, app, partiallyReceived,
            partiallyReceivedAccepted.FulfillmentId, 10m);
        var partialSource = app.CreateReceivingSource(
            partiallyReceived, partiallyReceivedAccepted.FulfillmentId,
            "DEL-PARTIAL");
        app.RegisterDispatchedDeliveryForDashboard(partiallyReceived, partialSource);
        var partialReceiving = app.CreateReceivingService(
            app.ProcessingAccessContext, partialSource);
        var partialDeliveryId = partialSource.Delivery.Id;
        var partialDeliveryItemId = partialSource.Delivery.Items[0].Id;
        await partialReceiving.ReceiveAsync(
            partialDeliveryId,
            new ReceiveDeliveryRequest(
                Guid.NewGuid(),
                app.RequesterId,
                [new(partialDeliveryItemId, 4m)],
                "First batch"),
            CancellationToken.None);
        var firstExceptionDetails = await partialReceiving.RecordExceptionAsync(
            partialDeliveryId,
            new RecordReceivingExceptionRequest(
                Guid.NewGuid(), partialDeliveryItemId, "MissingQuantity", 2m,
                "Shortage one"),
            CancellationToken.None);
        var openException = Assert.Single(firstExceptionDetails.Exceptions);
        var secondExceptionDetails = await partialReceiving.RecordExceptionAsync(
            partialDeliveryId,
            new RecordReceivingExceptionRequest(
                Guid.NewGuid(), partialDeliveryItemId, "IncorrectQuantity", 1m,
                "Shortage two"),
            CancellationToken.None);
        var underReviewException = secondExceptionDetails.Exceptions
            .Single(exception => exception.Id != openException.Id);
        await partialReceiving.ReviewExceptionAsync(
            partialDeliveryId,
            underReviewException.Id,
            new ReviewReceivingExceptionRequest(Guid.NewGuid()),
            CancellationToken.None);

        var completedRequisition = app.AddRequisition(
            "CS-26-12-106", app.SecondDepartmentId, app.SecondRequesterId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-2));
        var completedAccepted = await processing.AcceptAsync(
            completedRequisition.RequisitionId, app.ProcessingEmployeeId);
        await PrepareAndPackAsync(
            processing, app, completedRequisition,
            completedAccepted.FulfillmentId, 10m);
        await VerifyAndIssueAsync(
            processing, app, completedRequisition,
            completedAccepted.FulfillmentId, 10m);
        var completedSource = app.CreateReceivingSource(
            completedRequisition, completedAccepted.FulfillmentId,
            "DEL-COMPLETE");
        app.RegisterDispatchedDeliveryForDashboard(
            completedRequisition, completedSource);
        var completedReceiving = app.CreateReceivingService(
            app.ProcessingAccessContext, completedSource);
        await completedReceiving.ReceiveAsync(
            completedSource.Delivery.Id,
            new ReceiveDeliveryRequest(
                Guid.NewGuid(),
                app.SecondRequesterId,
                [new(completedSource.Delivery.Items[0].Id, 10m)],
                null),
            CancellationToken.None);
        var completedDetails = await processing.GetByIdAsync(
            completedAccepted.FulfillmentId);
        Assert.Equal("Completed", completedDetails!.FulfillmentStatus);

        var dashboard = await processing.GetDashboardAsync();

        Assert.Equal("ProcessingDepartment", dashboard.AccessScope);
        Assert.Equal(app.ProcessingDepartmentId, dashboard.DepartmentId);
        Assert.Null(dashboard.Requesting);

        var operations = Assert.IsType<FulfillmentDashboardOperationsResponse>(
            dashboard.Operations);
        Assert.Equal(0, operations.PendingAcceptance);
        Assert.Equal(5, operations.InProgress);
        Assert.Equal(0, operations.OnHold);
        Assert.Equal(0, operations.PreparingDeliveries);
        Assert.Equal(0, operations.ReadyForDispatchDeliveries);
        Assert.Equal(2, operations.DispatchedDeliveries);
        Assert.Equal(6, operations.AcceptedFulfillmentRecords);
        Assert.Equal(2, operations.IssuedFulfillmentRecords);
        Assert.Equal(1, operations.ItemsBeingPrepared);
        Assert.Equal(1, operations.ItemsAwaitingVerification);
        Assert.Equal(1, operations.ItemsReadyForIssuance);
        Assert.Equal(1, operations.DispatchedAwaitingReceivingDeliveries);
        Assert.Equal(1, operations.PartiallyReceivedDeliveries);
        Assert.Equal(1, operations.OpenDiscrepancies);
        Assert.Equal(1, operations.UnderReviewDiscrepancies);
        Assert.Equal(0, operations.ResolvedDiscrepancies);
        Assert.Equal(1, operations.CompletedFulfillments);

        Assert.Equal(6, operations.Timings.ApprovalToAcceptance.SampleCount);
        Assert.NotNull(operations.Timings.ApprovalToAcceptance.AverageHours);
        Assert.Equal(3, operations.Timings.AcceptanceToVerification.SampleCount);
        Assert.Equal(2, operations.Timings.IssuanceToDispatch.SampleCount);
        Assert.Equal(2, operations.Timings.DispatchToFirstReceiving.SampleCount);

        Assert.Equal(10, operations.RecentActivity.Count);
        Assert.Equal(
            operations.RecentActivity.Count,
            operations.RecentActivity.Select(activity => activity.Id).Distinct().Count());
        Assert.Contains(operations.RecentActivity, activity =>
            activity.ActivityType == "Completed");
        Assert.Contains(operations.RecentActivity, activity =>
            activity.ActivityType == "DiscrepancyUnderReview");
        Assert.True(operations.RecentActivity
            .Zip(operations.RecentActivity.Skip(1),
                (left, right) => left.OccurredAtUtc >= right.OccurredAtUtc)
            .All(ordered => ordered));
    }

    [Fact]
    public async Task Dashboard_RequestingDepartment_ReportsScopedTotalsAndDiscrepanciesWithoutOperations()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        app.Inventory.SetAvailableAt(app.LocationId, 10m);
        var processing = app.CreateService(app.ProcessingAccessContext);

        app.AddRequisition(
            "CS-26-12-201", app.RequestingDepartmentId, app.RequesterId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-4));

        var partiallyReceived = app.AddRequisition(
            "CS-26-12-202", app.RequestingDepartmentId, app.RequesterId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-3));
        var partiallyReceivedAccepted = await processing.AcceptAsync(
            partiallyReceived.RequisitionId, app.ProcessingEmployeeId);
        await PrepareAndPackAsync(
            processing, app, partiallyReceived,
            partiallyReceivedAccepted.FulfillmentId, 10m);
        await VerifyAndIssueAsync(
            processing, app, partiallyReceived,
            partiallyReceivedAccepted.FulfillmentId, 10m);
        var partialSource = app.CreateReceivingSource(
            partiallyReceived, partiallyReceivedAccepted.FulfillmentId,
            "DEL-OWN-PARTIAL");
        app.RegisterDispatchedDeliveryForDashboard(partiallyReceived, partialSource);
        var partialReceiving = app.CreateReceivingService(
            app.ProcessingAccessContext, partialSource);
        var partialDeliveryId = partialSource.Delivery.Id;
        var partialDeliveryItemId = partialSource.Delivery.Items[0].Id;
        await partialReceiving.ReceiveAsync(
            partialDeliveryId,
            new ReceiveDeliveryRequest(
                Guid.NewGuid(),
                app.RequesterId,
                [new(partialDeliveryItemId, 4m)],
                "Partial delivery"),
            CancellationToken.None);
        var reportedOpen = await partialReceiving.RecordExceptionAsync(
            partialDeliveryId,
            new RecordReceivingExceptionRequest(
                Guid.NewGuid(), partialDeliveryItemId, "MissingQuantity", 2m,
                "Open shortage"),
            CancellationToken.None);
        var openException = Assert.Single(reportedOpen.Exceptions);
        var reportedReview = await partialReceiving.RecordExceptionAsync(
            partialDeliveryId,
            new RecordReceivingExceptionRequest(
                Guid.NewGuid(), partialDeliveryItemId, "DamagedItem", 1m,
                "Damaged item under review"),
            CancellationToken.None);
        var underReviewException = reportedReview.Exceptions
            .Single(exception => exception.Id != openException.Id);
        await partialReceiving.ReviewExceptionAsync(
            partialDeliveryId,
            underReviewException.Id,
            new ReviewReceivingExceptionRequest(Guid.NewGuid()),
            CancellationToken.None);
        var reportedResolvable = await partialReceiving.RecordExceptionAsync(
            partialDeliveryId,
            new RecordReceivingExceptionRequest(
                Guid.NewGuid(), partialDeliveryItemId, "IncorrectQuantity", 1m,
                "Resolvable quantity issue"),
            CancellationToken.None);
        var resolvableException = reportedResolvable.Exceptions
            .Single(exception => exception.Status == "Open" &&
                                 exception.Id != openException.Id);
        await partialReceiving.ReviewExceptionAsync(
            partialDeliveryId,
            resolvableException.Id,
            new ReviewReceivingExceptionRequest(Guid.NewGuid()),
            CancellationToken.None);
        await partialReceiving.ResolveExceptionAsync(
            partialDeliveryId,
            resolvableException.Id,
            new ResolveReceivingExceptionRequest(
                Guid.NewGuid(),
                "Verified delivery documents",
                "No stock adjustment required",
                null),
            CancellationToken.None);

        var completedRequisition = app.AddRequisition(
            "CS-26-12-203", app.RequestingDepartmentId, app.RequesterId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-2));
        var completedAccepted = await processing.AcceptAsync(
            completedRequisition.RequisitionId, app.ProcessingEmployeeId);
        await PrepareAndPackAsync(
            processing, app, completedRequisition,
            completedAccepted.FulfillmentId, 10m);
        await VerifyAndIssueAsync(
            processing, app, completedRequisition,
            completedAccepted.FulfillmentId, 10m);
        var completedSource = app.CreateReceivingSource(
            completedRequisition, completedAccepted.FulfillmentId,
            "DEL-OWN-COMPLETE");
        app.RegisterDispatchedDeliveryForDashboard(
            completedRequisition, completedSource);
        var completedReceiving = app.CreateReceivingService(
            app.ProcessingAccessContext, completedSource);
        await completedReceiving.ReceiveAsync(
            completedSource.Delivery.Id,
            new ReceiveDeliveryRequest(
                Guid.NewGuid(),
                app.RequesterId,
                [new(completedSource.Delivery.Items[0].Id, 10m)],
                null),
            CancellationToken.None);
        var completedDetails = await processing.GetByIdAsync(
            completedAccepted.FulfillmentId);
        Assert.Equal("Completed", completedDetails!.FulfillmentStatus);

        var otherDepartment = app.AddRequisition(
            "CS-26-12-204", app.SecondDepartmentId, app.SecondRequesterId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-1));
        var otherAccepted = await processing.AcceptAsync(
            otherDepartment.RequisitionId, app.ProcessingEmployeeId);
        await PrepareAndPackAsync(
            processing, app, otherDepartment, otherAccepted.FulfillmentId, 10m);
        await VerifyAndIssueAsync(
            processing, app, otherDepartment, otherAccepted.FulfillmentId, 10m);
        var otherSource = app.CreateReceivingSource(
            otherDepartment, otherAccepted.FulfillmentId, "DEL-OTHER-001");
        app.RegisterDispatchedDeliveryForDashboard(otherDepartment, otherSource);
        var otherReceiving = app.CreateReceivingService(
            app.ProcessingAccessContext, otherSource);
        await otherReceiving.ReceiveAsync(
            otherSource.Delivery.Id,
            new ReceiveDeliveryRequest(
                Guid.NewGuid(),
                app.SecondRequesterId,
                [new(otherSource.Delivery.Items[0].Id, 3m)],
                "Other department partial"),
            CancellationToken.None);
        await otherReceiving.RecordExceptionAsync(
            otherSource.Delivery.Id,
            new RecordReceivingExceptionRequest(
                Guid.NewGuid(), otherSource.Delivery.Items[0].Id,
                "MissingQuantity", 2m, "Other department issue"),
            CancellationToken.None);

        var requestingService = app.CreateService(app.RequestingAccessContext);
        var dashboard = await requestingService.GetDashboardAsync();

        Assert.Equal("RequestingDepartment", dashboard.AccessScope);
        Assert.Equal(app.RequestingDepartmentId, dashboard.DepartmentId);
        Assert.Null(dashboard.Operations);

        Assert.Equal(3, dashboard.Requisitions.Count);
        Assert.DoesNotContain(dashboard.Requisitions, row =>
            row.RequisitionId == otherDepartment.RequisitionId);
        Assert.Equal(2, dashboard.Deliveries.Count);
        Assert.All(dashboard.Deliveries, row =>
            Assert.Equal(app.RequestingDepartmentId,
                app.Requisitions.Requisitions[row.RequisitionId].DepartmentId));
        Assert.DoesNotContain(dashboard.Deliveries, row =>
            row.DeliveryNumber == "DEL-OTHER-001");
        Assert.Equal("PartiallyReceived", dashboard.Deliveries
            .Single(row => row.DeliveryNumber == "DEL-OWN-PARTIAL").ReceivingStatus);
        Assert.Equal("Received", dashboard.Deliveries
            .Single(row => row.DeliveryNumber == "DEL-OWN-COMPLETE").ReceivingStatus);

        var requesting = Assert.IsType<FulfillmentDashboardRequestingResponse>(
            dashboard.Requesting);
        var statusCounts = requesting.RequisitionStatuses
            .ToDictionary(row => row.Status, row => row.Count);
        Assert.Equal(3, statusCounts.Values.Sum());
        Assert.Equal(1, statusCounts["Pending"]);
        Assert.Equal(1, statusCounts["PartiallyReceived"]);
        Assert.Equal(1, statusCounts["Completed"]);

        Assert.Equal(3, requesting.ItemCount);
        Assert.Equal(2, requesting.ItemsFullyIssued);
        Assert.Equal(0, requesting.ItemsPartiallyIssued);
        Assert.Equal(1, requesting.ItemsNotIssued);
        Assert.Equal(30m, requesting.ApprovedQuantity);
        Assert.Equal(20m, requesting.IssuedQuantity);
        Assert.Equal(14m, requesting.ReceivedQuantity);
        Assert.Equal(10m, requesting.OutstandingIssueQuantity);
        Assert.Equal(6m, requesting.OutstandingReceiptQuantity);
        Assert.Equal(2, requesting.DispatchedDeliveries);
        Assert.Equal(1, requesting.ReceivedDeliveries);
        Assert.Equal(1, requesting.PartiallyReceivedDeliveries);
        Assert.Equal(1, requesting.OutstandingDeliveries);
        Assert.Equal(1, requesting.OpenDiscrepancies);
        Assert.Equal(1, requesting.UnderReviewDiscrepancies);
        Assert.Equal(1, requesting.ResolvedDiscrepancies);

        Assert.Equal(3, requesting.Discrepancies.Count);
        Assert.All(requesting.Discrepancies, row =>
        {
            Assert.Equal("CS-26-12-202", row.RequisitionNumber);
            Assert.Equal("DEL-OWN-PARTIAL", row.DeliveryNumber);
            Assert.DoesNotContain("Other department", row.Description);
        });
        Assert.Equal(
            ["DamagedItem", "IncorrectQuantity", "MissingQuantity"],
            requesting.Discrepancies.Select(row => row.Type).OrderBy(type => type));
        Assert.Equal(
            ["Open", "Resolved", "UnderReview"],
            requesting.Discrepancies.Select(row => row.Status).OrderBy(status => status));

        Assert.Equal(2, dashboard.Summary.OpenRequisitions);
        Assert.Equal(1, dashboard.Summary.CompletedRequisitions);
        Assert.Equal(0, dashboard.Summary.OpenDeliveries);
        Assert.Equal(2, dashboard.Summary.DispatchedDeliveries);
    }

    [Fact]
    public async Task Hold_BlocksPreparation_AndResumeRestoresStatus()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);

        var held = await service.PlaceOnHoldAsync(
            accepted.FulfillmentId,
            new HoldFulfillmentRequest { Reason = "Waiting for stock arrival." },
            app.ProcessingEmployeeId);

        Assert.Equal("OnHold", held.FulfillmentStatus);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.PrepareAsync(
                accepted.FulfillmentId,
                requisition.Items.Single().RequisitionItemId,
                new PrepareFulfillmentItemRequest
                {
                    WarehouseId = app.WarehouseId,
                    StorageLocationId = app.LocationId,
                    Quantity = 1m
                },
                app.ProcessingEmployeeId));

        var resumed = await service.ResumeAsync(
            accepted.FulfillmentId, app.ProcessingEmployeeId);

        Assert.Equal("Accepted", resumed.FulfillmentStatus);
        Assert.Contains(resumed.Events, evt => evt.EventType == "FulfillmentResumed");
    }

    [Fact]
    public async Task Allocate_SupportsPartialAllocation_AndPreventsExceedingApproved()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        var partial = await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 4m },
            app.ProcessingEmployeeId);

        var item = Assert.Single(partial.Items);
        Assert.Equal(4m, item.AllocatedQuantity);
        Assert.Equal(6m, item.RemainingToAllocateQuantity);
        Assert.Equal(0m, item.PreparedQuantity);
        Assert.Equal(6m, app.Inventory.AvailableAt(app.LocationId));
        Assert.Equal(0, app.IssuanceGateway.CallCount);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AllocateAsync(
                accepted.FulfillmentId,
                itemId,
                new AllocateFulfillmentItemRequest { Quantity = 7m },
                app.ProcessingEmployeeId));

        var complete = await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 6m },
            app.ProcessingEmployeeId);

        Assert.Equal(10m, Assert.Single(complete.Items).AllocatedQuantity);
        Assert.Contains(complete.Events, evt => evt.EventType == "ItemAllocated");
    }

    [Fact]
    public async Task Package_SupportsMultiplePackages_IsIdempotent_AndPreventsExceedingPrepared()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 10m },
            app.ProcessingEmployeeId);

        await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m
            },
            app.ProcessingEmployeeId);

        // Cannot pack more than the prepared quantity.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreatePackageAsync(
                accepted.FulfillmentId,
                new CreateFulfillmentPackageRequest
                {
                    RequestId = Guid.NewGuid(),
                    Items = [new CreateFulfillmentPackageItemRequest
                    {
                        RequisitionItemId = itemId,
                        QuantityPacked = 7m
                    }]
                },
                app.ProcessingEmployeeId));

        var firstRequestId = Guid.NewGuid();
        var firstRequest = new CreateFulfillmentPackageRequest
        {
            RequestId = firstRequestId,
            PackageNumber = "PKG-A",
            Items = [new CreateFulfillmentPackageItemRequest
            {
                RequisitionItemId = itemId,
                QuantityPacked = 4m
            }]
        };

        var first = await service.CreatePackageAsync(
            accepted.FulfillmentId, firstRequest, app.ProcessingEmployeeId);

        Assert.Equal(4m, Assert.Single(first.Items).PackedQuantity);
        Assert.Single(first.Packages);
        Assert.Equal(6m, app.Inventory.AvailableAt(app.LocationId));
        Assert.Equal(0, app.IssuanceGateway.CallCount);

        // Replaying the same package request does not pack twice.
        var replay = await service.CreatePackageAsync(
            accepted.FulfillmentId, firstRequest, app.ProcessingEmployeeId);

        Assert.Equal(4m, Assert.Single(replay.Items).PackedQuantity);
        Assert.Single(replay.Packages);

        var second = await service.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                PackageNumber = "PKG-B",
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 2m
                }]
            },
            app.ProcessingEmployeeId);

        var item = Assert.Single(second.Items);
        Assert.Equal(6m, item.PackedQuantity);
        Assert.Equal(0m, item.RemainingToPackQuantity);
        Assert.Equal(2, second.Packages.Count);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreatePackageAsync(
                accepted.FulfillmentId,
                new CreateFulfillmentPackageRequest
                {
                    RequestId = Guid.NewGuid(),
                    Items = [new CreateFulfillmentPackageItemRequest
                    {
                        RequisitionItemId = itemId,
                        QuantityPacked = 1m
                    }]
                },
                app.ProcessingEmployeeId));
    }

    [Fact]
    public async Task PartialFlow_RequiresPackingAndVerification_ThenReleasesWithoutCompleting()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var processingService = app.CreateService(app.ProcessingAccessContext);
        var accepted = await processingService.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        app.Inventory.SetAvailableAt(app.LocationId, 10m);

        await processingService.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 6m },
            app.ProcessingEmployeeId);

        await processingService.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m
            },
            app.ProcessingEmployeeId);

        // Verification requires prepared quantities to be packed first.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => processingService.VerifyAsync(
                accepted.FulfillmentId,
                new VerifyFulfillmentRequest(),
                app.ProcessingEmployeeId));

        await processingService.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 6m
                }]
            },
            app.ProcessingEmployeeId);

        var verified = await processingService.VerifyAsync(
            accepted.FulfillmentId,
            new VerifyFulfillmentRequest(),
            app.ProcessingEmployeeId);
        Assert.True(verified.IsVerified);

        var firstIssue = await processingService.IssueAsync(
            accepted.FulfillmentId,
            new IssueFulfillmentRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new IssueFulfillmentItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityIssued = 6m
                }]
            },
            app.ProcessingEmployeeId);

        Assert.Equal("PartiallyReleased", firstIssue.FulfillmentStatus);
        Assert.Equal(6m, Assert.Single(firstIssue.Items).IssuedQuantity);
        Assert.Equal(1, app.IssuanceGateway.CallCount);

        // Cannot issue more than the verified packed quantity.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => processingService.IssueAsync(
                accepted.FulfillmentId,
                new IssueFulfillmentRequest
                {
                    RequestId = Guid.NewGuid(),
                    Items = [new IssueFulfillmentItemRequest
                    {
                        RequisitionItemId = itemId,
                        QuantityIssued = 1m
                    }]
                },
                app.ProcessingEmployeeId));
        Assert.Equal(1, app.IssuanceGateway.CallCount);

        await processingService.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 4m },
            app.ProcessingEmployeeId);

        var afterReallocation = await processingService.GetByIdAsync(
            accepted.FulfillmentId);
        Assert.False(afterReallocation!.IsVerified);

        await processingService.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 4m
            },
            app.ProcessingEmployeeId);

        await processingService.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 4m
                }]
            },
            app.ProcessingEmployeeId);

        await processingService.VerifyAsync(
            accepted.FulfillmentId,
            new VerifyFulfillmentRequest(),
            app.ProcessingEmployeeId);

        var secondIssue = await processingService.IssueAsync(
            accepted.FulfillmentId,
            new IssueFulfillmentRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new IssueFulfillmentItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityIssued = 4m
                }]
            },
            app.ProcessingEmployeeId);

        Assert.Equal("Released", secondIssue.FulfillmentStatus);
        Assert.Null(secondIssue.CompletedAtUtc);
        Assert.Equal(10m, Assert.Single(secondIssue.Items).IssuedQuantity);
        Assert.Equal(2, secondIssue.Issuances.Count);
        Assert.Equal(2, app.IssuanceGateway.CallCount);
    }

    [Fact]
    public async Task Documents_UseSavedRecords_AndAreDeniedToRequestingDepartment()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var processingService = app.CreateService(app.ProcessingAccessContext);
        var requestingService = app.CreateService(app.RequestingAccessContext);
        var accepted = await processingService.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await processingService.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 6m },
            app.ProcessingEmployeeId);

        await processingService.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m,
                Remarks = "Pick from aisle 1"
            },
            app.ProcessingEmployeeId);

        await processingService.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                PackageNumber = "PKG-001",
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 4m
                }]
            },
            app.ProcessingEmployeeId);

        var picking = await processingService.GetPickingDocumentAsync(
            accepted.FulfillmentId);

        var pickingLine = Assert.Single(picking.Lines);
        Assert.Equal("Ballpen", pickingLine.ItemName);
        Assert.Equal("WH-001", pickingLine.WarehouseCode);
        Assert.Equal("A-01", pickingLine.StorageLocationCode);
        Assert.Equal(6m, pickingLine.QuantityPicked);
        Assert.Equal("Pick from aisle 1", pickingLine.Remarks);

        var packing = await processingService.GetPackingDocumentAsync(
            accepted.FulfillmentId);

        Assert.Equal(1, packing.PackageCount);
        Assert.Equal(4m, packing.TotalQuantityPacked);
        var package = Assert.Single(packing.Packages);
        Assert.Equal("PKG-001", package.PackageNumber);
        Assert.Equal(4m, Assert.Single(package.Items).QuantityPacked);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => requestingService.GetPickingDocumentAsync(accepted.FulfillmentId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => requestingService.GetPackingDocumentAsync(accepted.FulfillmentId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => requestingService.AllocateAsync(
                accepted.FulfillmentId,
                itemId,
                new AllocateFulfillmentItemRequest { Quantity = 1m },
                app.RequesterId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => requestingService.CreatePackageAsync(
                accepted.FulfillmentId,
                new CreateFulfillmentPackageRequest
                {
                    RequestId = Guid.NewGuid(),
                    Items = [new CreateFulfillmentPackageItemRequest
                    {
                        RequisitionItemId = itemId,
                        QuantityPacked = 1m
                    }]
                },
                app.RequesterId));
    }

    [Fact]
    public async Task DetailAndHistory_RequestingDepartment_AreDenied_AndProcessingAndGlobalAreAllowed()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var processingService = app.CreateService(app.ProcessingAccessContext);
        var requestingService = app.CreateService(app.RequestingAccessContext);
        var globalService = app.CreateService(app.GlobalAccessContext);
        var accepted = await processingService.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => requestingService.GetByIdAsync(accepted.FulfillmentId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => requestingService.GetByRequisitionIdAsync(requisition.RequisitionId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => requestingService.GetHistoryAsync(accepted.FulfillmentId));

        Assert.NotNull(await processingService.GetByIdAsync(accepted.FulfillmentId));
        Assert.NotNull(await globalService.GetByIdAsync(accepted.FulfillmentId));
    }

    [Fact]
    public async Task GlobalReadAccess_WithoutOperationalPermission_CannotWrite()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var globalReadOnly = app.CreateService(app.GlobalReadOnlyAccessContext);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => globalReadOnly.AcceptAsync(
                requisition.RequisitionId,
                app.RequesterId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => globalReadOnly.GetQueueAsync());
    }

    [Fact]
    public async Task Prepare_PartialAllocation_DoesNotRecordStockShortage()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 4m },
            app.ProcessingEmployeeId);

        var prepared = await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 4m
            },
            app.ProcessingEmployeeId);

        Assert.DoesNotContain(
            prepared.Events,
            evt => evt.EventType == "StockShortageIdentified");
    }

    [Fact]
    public async Task VerificationInvalidation_RecordsAuditEvents_ForAllocationAndPreparation()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        app.Inventory.SetAvailableAt(app.LocationId, 20m);
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 6m },
            app.ProcessingEmployeeId);
        await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m
            },
            app.ProcessingEmployeeId);
        await service.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 6m
                }]
            },
            app.ProcessingEmployeeId);
        await service.VerifyAsync(
            accepted.FulfillmentId,
            new VerifyFulfillmentRequest(),
            app.ProcessingEmployeeId);

        var afterAllocation = await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 4m },
            app.ProcessingEmployeeId);

        Assert.False(afterAllocation.IsVerified);
        var allocationEvent = Assert.Single(
            afterAllocation.Events,
            evt => evt.EventType == "VerificationInvalidated");
        Assert.Equal(app.ProcessingEmployeeId, allocationEvent.EmployeeId);
        Assert.Contains("allocation", allocationEvent.Remarks);

        await service.VerifyAsync(
            accepted.FulfillmentId,
            new VerifyFulfillmentRequest(),
            app.ProcessingEmployeeId);

        var afterPreparation = await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 4m
            },
            app.ProcessingEmployeeId);

        Assert.False(afterPreparation.IsVerified);
        var preparationEvent = afterPreparation.Events.Last(
            evt => evt.EventType == "VerificationInvalidated");
        Assert.Equal(app.ProcessingEmployeeId, preparationEvent.EmployeeId);
        Assert.Contains("preparation", preparationEvent.Remarks);
    }

    [Fact]
    public async Task Issue_DifferentRequestId_CannotExceedPackedQuantity()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        app.Inventory.SetAvailableAt(app.LocationId, 20m);
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 6m },
            app.ProcessingEmployeeId);
        await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m
            },
            app.ProcessingEmployeeId);
        await service.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 6m
                }]
            },
            app.ProcessingEmployeeId);
        await service.VerifyAsync(
            accepted.FulfillmentId,
            new VerifyFulfillmentRequest(),
            app.ProcessingEmployeeId);

        await service.IssueAsync(
            accepted.FulfillmentId,
            new IssueFulfillmentRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new IssueFulfillmentItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityIssued = 4m
                }]
            },
            app.ProcessingEmployeeId);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.IssueAsync(
                accepted.FulfillmentId,
                new IssueFulfillmentRequest
                {
                    RequestId = Guid.NewGuid(),
                    Items = [new IssueFulfillmentItemRequest
                    {
                        RequisitionItemId = itemId,
                        QuantityIssued = 4m
                    }]
                },
                app.ProcessingEmployeeId));

        var current = await service.GetByIdAsync(accepted.FulfillmentId);
        Assert.Equal(4m, Assert.Single(current!.Items).IssuedQuantity);
        Assert.Equal(1, app.IssuanceGateway.CallCount);
    }

    [Fact]
    public async Task Issue_GatewayFailure_DoesNotChangeFulfillment_AndRetrySucceeds()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 6m },
            app.ProcessingEmployeeId);
        await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m
            },
            app.ProcessingEmployeeId);
        await service.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 6m
                }]
            },
            app.ProcessingEmployeeId);
        await service.VerifyAsync(
            accepted.FulfillmentId,
            new VerifyFulfillmentRequest(),
            app.ProcessingEmployeeId);

        var requestId = Guid.NewGuid();
        var request = new IssueFulfillmentRequest
        {
            RequestId = requestId,
            Items = [new IssueFulfillmentItemRequest
            {
                RequisitionItemId = itemId,
                QuantityIssued = 6m
            }]
        };

        app.IssuanceGateway.Failure =
            new InvalidOperationException("Simulated issuance failure.");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.IssueAsync(
                accepted.FulfillmentId,
                request,
                app.ProcessingEmployeeId));

        var unchanged = await service.GetByIdAsync(accepted.FulfillmentId);
        Assert.Equal(0m, Assert.Single(unchanged!.Items).IssuedQuantity);
        Assert.DoesNotContain(
            unchanged.Events,
            evt => evt.EventType == "InventoryIssued");

        app.IssuanceGateway.Failure = null;
        var issued = await service.IssueAsync(
            accepted.FulfillmentId,
            request,
            app.ProcessingEmployeeId);
        Assert.Equal(6m, Assert.Single(issued.Items).IssuedQuantity);
        Assert.Equal(1, app.IssuanceGateway.CallCount);
    }

    [Fact]
    public async Task Package_ConflictingRequestId_ReturnsConflict()
    {
        await using var app = await FulfillmentTestApp.CreateAsync();
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 6m },
            app.ProcessingEmployeeId);
        await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m
            },
            app.ProcessingEmployeeId);

        var requestId = Guid.NewGuid();
        await service.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = requestId,
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 4m
                }]
            },
            app.ProcessingEmployeeId);

        await Assert.ThrowsAsync<FulfillmentConflictException>(
            () => service.CreatePackageAsync(
                accepted.FulfillmentId,
                new CreateFulfillmentPackageRequest
                {
                    RequestId = requestId,
                    Items = [new CreateFulfillmentPackageItemRequest
                    {
                        RequisitionItemId = itemId,
                        QuantityPacked = 2m
                    }]
                },
                app.ProcessingEmployeeId));
    }

    private static async Task PrepareAndPackAsync(
        FulfillmentService service,
        FulfillmentTestApp app,
        FulfillmentRequisitionSource requisition,
        Guid fulfillmentId,
        decimal quantity)
    {
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            fulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = quantity },
            app.ProcessingEmployeeId);
        await service.PrepareAsync(
            fulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = quantity
            },
            app.ProcessingEmployeeId);
        await service.CreatePackageAsync(
            fulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                Items =
                [
                    new CreateFulfillmentPackageItemRequest
                    {
                        RequisitionItemId = itemId,
                        QuantityPacked = quantity
                    }
                ]
            },
            app.ProcessingEmployeeId);
    }

    private static async Task<FulfillmentDetailsResponse> VerifyAndIssueAsync(
        FulfillmentService service,
        FulfillmentTestApp app,
        FulfillmentRequisitionSource requisition,
        Guid fulfillmentId,
        decimal quantity)
    {
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.VerifyAsync(
            fulfillmentId,
            new VerifyFulfillmentRequest(),
            app.ProcessingEmployeeId);
        return await service.IssueAsync(
            fulfillmentId,
            new IssueFulfillmentRequest
            {
                RequestId = Guid.NewGuid(),
                Items =
                [
                    new IssueFulfillmentItemRequest
                    {
                        RequisitionItemId = itemId,
                        QuantityIssued = quantity
                    }
                ]
            },
            app.ProcessingEmployeeId);
    }

    [Fact]
    public async Task Prepare_FirstStep_RaisesPreparationStartedOnce()
    {
        var sink = new RecordingFulfillmentNotificationSink();
        await using var app = await FulfillmentTestApp.CreateAsync(sink);
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 5m },
            app.ProcessingEmployeeId);

        var prepare = new PrepareFulfillmentItemRequest
        {
            WarehouseId = app.WarehouseId,
            StorageLocationId = app.LocationId,
            Quantity = 2m
        };
        await service.PrepareAsync(
            accepted.FulfillmentId, itemId, prepare, app.ProcessingEmployeeId);
        await service.PrepareAsync(
            accepted.FulfillmentId, itemId, prepare, app.ProcessingEmployeeId);

        var notification = Assert.Single(sink.Notifications);
        Assert.Equal(
            FulfillmentNotificationKind.PreparationStarted,
            notification.Kind);
        Assert.Equal(accepted.FulfillmentId, notification.FulfillmentId);
        Assert.Equal(requisition.RequisitionId, notification.RequisitionId);
        Assert.Equal(requisition.RequisitionNumber, notification.RequisitionNumber);
        Assert.Equal(app.ProcessingEmployeeId, notification.ActorEmployeeId);
    }

    [Fact]
    public async Task Prepare_InsufficientStockAtLocation_RaisesShortage()
    {
        var sink = new RecordingFulfillmentNotificationSink();
        await using var app = await FulfillmentTestApp.CreateAsync(sink);
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 10m },
            app.ProcessingEmployeeId);
        await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m
            },
            app.ProcessingEmployeeId);

        Assert.Contains(
            sink.Notifications,
            item => item.Kind == FulfillmentNotificationKind.PreparationStarted);
        var shortage = Assert.Single(
            sink.Notifications,
            item => item.Kind == FulfillmentNotificationKind.StockShortage);
        Assert.Equal(itemId, shortage.RequisitionItemId);
        Assert.Equal(app.ProcessingEmployeeId, shortage.ActorEmployeeId);
        Assert.Contains("only 0", shortage.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Cancel_RaisesCancelledNotification_WithReason()
    {
        var sink = new RecordingFulfillmentNotificationSink();
        await using var app = await FulfillmentTestApp.CreateAsync(sink);
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);

        await service.CancelAsync(
            accepted.FulfillmentId,
            new HoldFulfillmentRequest { Reason = "Requestor withdrew request." },
            app.ProcessingEmployeeId);

        var notification = Assert.Single(sink.Notifications);
        Assert.Equal(FulfillmentNotificationKind.Cancelled, notification.Kind);
        Assert.Equal(accepted.FulfillmentId, notification.FulfillmentId);
        Assert.Equal(app.ProcessingEmployeeId, notification.ActorEmployeeId);
        Assert.Equal("Requestor withdrew request.", notification.Detail);
    }

    [Fact]
    public async Task Issue_PostsIssuanceNotificationOnce_AndReplayIsSilent()
    {
        var sink = new RecordingFulfillmentNotificationSink();
        await using var app = await FulfillmentTestApp.CreateAsync(sink);
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);
        var itemId = requisition.Items.Single().RequisitionItemId;

        await service.AllocateAsync(
            accepted.FulfillmentId,
            itemId,
            new AllocateFulfillmentItemRequest { Quantity = 6m },
            app.ProcessingEmployeeId);
        await service.PrepareAsync(
            accepted.FulfillmentId,
            itemId,
            new PrepareFulfillmentItemRequest
            {
                WarehouseId = app.WarehouseId,
                StorageLocationId = app.LocationId,
                Quantity = 6m
            },
            app.ProcessingEmployeeId);
        await service.CreatePackageAsync(
            accepted.FulfillmentId,
            new CreateFulfillmentPackageRequest
            {
                RequestId = Guid.NewGuid(),
                Items = [new CreateFulfillmentPackageItemRequest
                {
                    RequisitionItemId = itemId,
                    QuantityPacked = 6m
                }]
            },
            app.ProcessingEmployeeId);
        await service.VerifyAsync(
            accepted.FulfillmentId,
            new VerifyFulfillmentRequest(),
            app.ProcessingEmployeeId);

        var request = new IssueFulfillmentRequest
        {
            RequestId = Guid.NewGuid(),
            Items = [new IssueFulfillmentItemRequest
            {
                RequisitionItemId = itemId,
                QuantityIssued = 6m
            }]
        };

        var issued = await service.IssueAsync(
            accepted.FulfillmentId, request, app.ProcessingEmployeeId);
        await service.IssueAsync(
            accepted.FulfillmentId, request, app.ProcessingEmployeeId);

        var gatewayResult = Assert.Single(app.IssuanceGateway.Results.Values);
        var posted = Assert.Single(
            sink.Notifications,
            item => item.Kind == FulfillmentNotificationKind.IssuancePosted);
        Assert.Equal(gatewayResult.IssuanceId, posted.IssuanceId);
        Assert.Equal(gatewayResult.IssuanceNumber, posted.IssuanceNumber);
        Assert.Equal(app.ProcessingEmployeeId, posted.ActorEmployeeId);
        Assert.Equal(accepted.FulfillmentId, posted.FulfillmentId);
        Assert.Single(issued.Issuances);
    }

    [Fact]
    public async Task Cancel_WhenNotificationFails_StillCommitsCancellation()
    {
        var sink = new RecordingFulfillmentNotificationSink
        {
            Failure = new InvalidOperationException("Notification down.")
        };
        await using var app = await FulfillmentTestApp.CreateAsync(sink);
        var requisition = app.AddRequisition(
            "CS-26-12-001", app.RequestingDepartmentId, app.RequesterId);
        var service = app.CreateService(app.ProcessingAccessContext);
        var accepted = await service.AcceptAsync(
            requisition.RequisitionId, app.ProcessingEmployeeId);

        var cancelled = await service.CancelAsync(
            accepted.FulfillmentId,
            new HoldFulfillmentRequest { Reason = "No longer needed." },
            app.ProcessingEmployeeId);

        Assert.Equal(1, sink.AttemptCount);
        Assert.Equal("Cancelled", cancelled.FulfillmentStatus);
    }
}

internal sealed class FakeReceivingSource(ReceivingDelivery delivery, ReceivingIssuance issuance)
    : IReceivingDeliverySource, IReceivingStockReturn
{
    public ReceivingDelivery Delivery { get; set; } = delivery;
    public int StockReceipts { get; private set; }

    public Task<IReadOnlyList<ReceivingDelivery>> GetDispatchedAsync(CancellationToken token, Guid? requisitionId = null) =>
        Task.FromResult<IReadOnlyList<ReceivingDelivery>>(
            Delivery.IsDispatched && (requisitionId is null || Delivery.RequisitionId == requisitionId) ? [Delivery] : []);
    public Task<ReceivingDelivery?> GetByIdAsync(Guid id, CancellationToken token) =>
        Task.FromResult<ReceivingDelivery?>(Delivery.Id == id ? Delivery : null);
    public Task<ReceivingIssuance?> GetIssuanceAsync(Guid id, CancellationToken token) =>
        Task.FromResult<ReceivingIssuance?>(issuance.Id == id ? issuance : null);
    public Task<IReadOnlyList<ReceivingEmployee>> GetActiveReceiversAsync(CancellationToken token) =>
        Task.FromResult<IReadOnlyList<ReceivingEmployee>>([]);
    public Task<WarehouseReturnReference> RestockAsync(Guid issuanceId, Guid requestId, Guid locationId,
        string reason, IReadOnlyDictionary<Guid, decimal> quantitiesByIssuanceItem, CancellationToken token)
    {
        Assert.Equal(issuance.Id, issuanceId);
        Assert.Equal(3m, Assert.Single(quantitiesByIssuanceItem).Value);
        StockReceipts++;
        return Task.FromResult(new WarehouseReturnReference(Guid.NewGuid(), "RTR-TEST-001"));
    }
}

internal sealed class FulfillmentTestApp : IAsyncDisposable
{
    private readonly FulfillmentDbContext _db;
    private readonly FakeFulfillmentRepository _repository;
    private readonly IFulfillmentNotificationSink? _notificationSink;

    private FulfillmentTestApp(
        FulfillmentDbContext db,
        FakeFulfillmentRepository repository,
        FakeFulfillmentRequisitionSource requisitions,
        FakeFulfillmentApprovals approvals,
        FakeFulfillmentOrganization organization,
        FakeFulfillmentInventory inventory,
        FakeFulfillmentIssuanceGateway gateway,
        FakeFulfillmentDeliveryLookup deliveryLookup,
        FakeFulfillmentProcessingDepartment processingDepartment,
        Guid requestingDepartmentId,
        Guid secondDepartmentId,
        Guid processingDepartmentId,
        Guid requesterId,
        Guid secondRequesterId,
        Guid processingEmployeeId,
        Guid warehouseId,
        Guid locationId,
        Guid otherLocationId,
        IFulfillmentNotificationSink? notificationSink)
    {
        _db = db;
        _repository = repository;
        _notificationSink = notificationSink;
        Requisitions = requisitions;
        Approvals = approvals;
        Organization = organization;
        Inventory = inventory;
        IssuanceGateway = gateway;
        DeliveryLookup = deliveryLookup;
        ProcessingDepartment = processingDepartment;
        RequestingDepartmentId = requestingDepartmentId;
        SecondDepartmentId = secondDepartmentId;
        ProcessingDepartmentId = processingDepartmentId;
        RequesterId = requesterId;
        SecondRequesterId = secondRequesterId;
        ProcessingEmployeeId = processingEmployeeId;
        WarehouseId = warehouseId;
        LocationId = locationId;
        OtherLocationId = otherLocationId;
    }

    public FakeFulfillmentRequisitionSource Requisitions { get; }
    public FakeFulfillmentApprovals Approvals { get; }
    public FakeFulfillmentOrganization Organization { get; }
    public FakeFulfillmentInventory Inventory { get; }
    public FakeFulfillmentIssuanceGateway IssuanceGateway { get; }
    public FakeFulfillmentDeliveryLookup DeliveryLookup { get; }
    public FakeFulfillmentDashboardInventorySource DashboardInventory { get; } = new();
    public FakeFulfillmentProcessingDepartment ProcessingDepartment { get; }
    public FakeReceivingDeliverySource ReceivingDeliverySource { get; } = new();

    public Guid RequestingDepartmentId { get; }
    public Guid SecondDepartmentId { get; }
    public Guid ProcessingDepartmentId { get; }
    public Guid RequesterId { get; }
    public Guid SecondRequesterId { get; }
    public Guid ProcessingEmployeeId { get; }
    public Guid WarehouseId { get; }
    public Guid LocationId { get; }
    public Guid OtherLocationId { get; }

    private static readonly string[] FulfillmentPermissions =
    [
        "fulfillment.read",
        "fulfillment.accept",
        "fulfillment.prepare",
        "fulfillment.verify",
        "fulfillment.issue",
        "fulfillment.receive",
        "requisitions.returns.create"
    ];

    public AccessContext ProcessingAccessContext =>
        new(
            Guid.NewGuid(),
            ProcessingEmployeeId,
            ProcessingDepartmentId,
            FulfillmentPermissions);

    public AccessContext RequestingAccessContext =>
        new(Guid.NewGuid(), RequesterId, RequestingDepartmentId, FulfillmentPermissions);

    public AccessContext SecondDepartmentAccessContext =>
        new(
            Guid.NewGuid(),
            SecondRequesterId,
            SecondDepartmentId,
            FulfillmentPermissions);

    public AccessContext GlobalAccessContext =>
        new(
            Guid.NewGuid(),
            RequesterId,
            RequestingDepartmentId,
            [AccessPermissions.DataGlobalRead, .. FulfillmentPermissions], isSystemAdministrator: true);

    public AccessContext GlobalReadOnlyAccessContext =>
        new(
            Guid.NewGuid(),
            RequesterId,
            RequestingDepartmentId,
            [AccessPermissions.DataGlobalRead]);

    public static Task<FulfillmentTestApp> CreateAsync(
        IFulfillmentNotificationSink? notificationSink = null)
    {
        var db = new FulfillmentDbContext(
            new DbContextOptionsBuilder<FulfillmentDbContext>()
                .UseInMemoryDatabase($"fulfillment-{Guid.NewGuid():N}")
                .Options);

        var organization = new FakeFulfillmentOrganization();
        var requestingDepartmentId = organization.AddDepartment("RC-001", "Accounting");
        var secondDepartmentId = organization.AddDepartment("RC-002", "Engineering");
        var processingDepartmentId = organization.AddDepartment("WH-001", "Central Warehouse");

        var requesterId = organization.AddEmployee(
            requestingDepartmentId, "EMP-001", "Maria", "Santos");
        var secondRequesterId = organization.AddEmployee(
            secondDepartmentId, "EMP-002", "Juan", "Dela Cruz");
        var processingEmployeeId = organization.AddEmployee(
            processingDepartmentId, "EMP-003", "Ana", "Reyes");

        var inventory = new FakeFulfillmentInventory();
        var warehouseId = inventory.AddWarehouse("WH-001", "Main Warehouse");
        var otherWarehouseId = inventory.AddWarehouse("WH-002", "Annex Warehouse");
        var locationId = inventory.AddLocation(warehouseId, "A-01", "Aisle 1");
        var otherLocationId = inventory.AddLocation(
            otherWarehouseId, "B-01", "Aisle 2");
        inventory.SetAvailableAt(locationId, 6m);

        var itemId = Guid.NewGuid();
        inventory.Items[itemId] =
            new FulfillmentInventoryItemInfo(itemId, "000001", "Ballpen", "Pieces", true);

        var app = new FulfillmentTestApp(
            db,
            new FakeFulfillmentRepository(db),
            new FakeFulfillmentRequisitionSource(),
            new FakeFulfillmentApprovals(),
            organization,
            inventory,
            new FakeFulfillmentIssuanceGateway(),
            new FakeFulfillmentDeliveryLookup(),
            new FakeFulfillmentProcessingDepartment(processingDepartmentId),
            requestingDepartmentId,
            secondDepartmentId,
            processingDepartmentId,
            requesterId,
            secondRequesterId,
            processingEmployeeId,
            warehouseId,
            locationId,
            otherLocationId,
            notificationSink);

        return Task.FromResult(app);
    }

    public FulfillmentRequisitionSource AddRequisition(
        string number,
        Guid departmentId,
        Guid requesterId,
        DateTime? approvedAtUtc = null,
        bool approvalCompleted = true,
        decimal approvedQuantity = 10m)
    {
        var requisitionId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var itemIdInInventory = Inventory.Items.Keys.First();

        var requisition = new FulfillmentRequisitionSource(
            requisitionId,
            number,
            approvalCompleted ? "Approved" : "Submitted",
            departmentId,
            requesterId,
            DateTime.UtcNow.AddDays(-1),
            "Office supplies",
            [new FulfillmentRequisitionItemSource(
                itemId, itemIdInInventory, approvedQuantity, 0m)]);

        Requisitions.Requisitions[requisitionId] = requisition;

        if (approvalCompleted)
        {
            var completedAt = approvedAtUtc ??
                new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);

            Approvals.Approvals[requisitionId] = new FulfillmentApprovalInfo(
                requisitionId,
                true,
                false,
                completedAt,
                [new FulfillmentApprovalStepInfo(1, ProcessingEmployeeId, "Approved", completedAt, null)]);
        }
        else
        {
            Approvals.Approvals[requisitionId] = new FulfillmentApprovalInfo(
                requisitionId,
                false,
                false,
                null,
                [new FulfillmentApprovalStepInfo(1, ProcessingEmployeeId, "Pending", null, null)]);
        }

        return requisition;
    }

    public Guid AddDelivery(
        Guid requisitionId,
        string deliveryNumber,
        string status,
        DateTime createdAtUtc,
        DateTime? readyForDispatchAtUtc = null,
        DateTime? dispatchedAtUtc = null)
    {
        var deliveryId = Guid.NewGuid();

        DeliveryLookup.Deliveries[deliveryId] = new FulfillmentDeliveryProgress(
            deliveryId,
            requisitionId,
            deliveryNumber,
            status,
            createdAtUtc,
            readyForDispatchAtUtc,
            dispatchedAtUtc);

        return deliveryId;
    }

    public FakeReceivingSource CreateReceivingSource(
        FulfillmentRequisitionSource requisition,
        Guid fulfillmentId,
        string deliveryNumber = "DEL-01")
    {
        var item = requisition.Items.Single();
        var issuanceId = Guid.NewGuid();
        return new FakeReceivingSource(new ReceivingDelivery(Guid.NewGuid(), deliveryNumber, requisition.RequisitionId,
            requisition.RequisitionNumber, "Accounting", fulfillmentId, issuanceId, DateTime.UtcNow, true,
            [new ReceivingDeliveryLine(Guid.NewGuid(), item.InventoryItemId, LocationId, item.QuantityRequested)]),
            new ReceivingIssuance(issuanceId, requisition.RequisitionId, "ISS-01", "Issued",
                [new ReceivingIssuanceLine(Guid.NewGuid(), item.RequisitionItemId, item.InventoryItemId, LocationId,
                    item.QuantityRequested, "Ballpen", "Pieces", "A-01")]));
    }

    public FulfillmentReceivingService CreateReceivingService(AccessContext accessContext, FakeReceivingSource source) =>
        new(new ReceivingRepository(_db), _repository, source, new FakeFulfillmentIssuanceUnitOfWork(),
            ProcessingDepartment, new SingleAccessContextProvider(accessContext), Organization, Inventory, source, Requisitions);

    public void RegisterDispatchedDeliveryForDashboard(
        FulfillmentRequisitionSource requisition,
        FakeReceivingSource source)
    {
        ReceivingDeliverySource.Dispatched.Add(source.Delivery);
        var dispatchedAtUtc = source.Delivery.DispatchedAtUtc ??
            throw new InvalidOperationException("The receiving source must be dispatched.");
        DeliveryLookup.Deliveries[source.Delivery.Id] = new FulfillmentDeliveryProgress(
            source.Delivery.Id,
            requisition.RequisitionId,
            source.Delivery.Number,
            "Dispatched",
            dispatchedAtUtc.AddHours(-1),
            dispatchedAtUtc.AddMinutes(-30),
            dispatchedAtUtc);
    }

    public FulfillmentService CreateService(AccessContext accessContext)
    {
        return new FulfillmentService(
            _repository,
            ProcessingDepartment,
            Requisitions,
            Approvals,
            Organization,
            Inventory,
            IssuanceGateway,
            new FakeFulfillmentIssuanceUnitOfWork(),
            DeliveryLookup,
            DashboardInventory,
            new ReceivingRepository(_db),
            ReceivingDeliverySource,
            new SingleAccessContextProvider(accessContext),
            _notificationSink);
    }

    public ValueTask DisposeAsync()
    {
        return _db.DisposeAsync();
    }
}

/// <summary>
/// In-memory repository over the real FulfillmentDbContext. It behaves like
/// the EF repository for tests, including loading items and events.
/// </summary>
internal sealed class FakeFulfillmentRepository : Fulfillment.Application.Interfaces.IFulfillmentRepository
{
    private readonly FulfillmentDbContext _db;

    public FakeFulfillmentRepository(FulfillmentDbContext db)
    {
        _db = db;
    }

    public async Task AddAsync(
        Fulfillment.Domain.Entities.FulfillmentRecord record,
        CancellationToken cancellationToken = default)
    {
        await _db.FulfillmentRecords.AddAsync(record, cancellationToken);
    }

    public Task<Fulfillment.Domain.Entities.FulfillmentRecord?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return _db.FulfillmentRecords
            .Include(record => record.Items)
            .Include(record => record.Events)
            .Include(record => record.PickingRecords)
            .Include(record => record.Packages)
                .ThenInclude(package => package.Items)
            .FirstOrDefaultAsync(record => record.Id == id, cancellationToken);
    }

    public Task<Guid?> GetRequisitionIdByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return _db.FulfillmentRecords
            .AsNoTracking()
            .Where(record => record.Id == id)
            .Select(record => (Guid?)record.RequisitionId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Fulfillment.Domain.Entities.FulfillmentRecord?> ReloadByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        _db.ChangeTracker.Clear();
        return await GetByIdAsync(id, cancellationToken);
    }

    public Task<Fulfillment.Domain.Entities.FulfillmentRecord?> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        return _db.FulfillmentRecords
            .Include(record => record.Items)
            .Include(record => record.Events)
            .Include(record => record.PickingRecords)
            .Include(record => record.Packages)
                .ThenInclude(package => package.Items)
            .FirstOrDefaultAsync(
                record => record.RequisitionId == requisitionId,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<Fulfillment.Domain.Entities.FulfillmentRecord>>
        GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await _db.FulfillmentRecords
            .Include(record => record.Items)
            .Include(record => record.Events)
            .Include(record => record.PickingRecords)
            .Include(record => record.Packages)
                .ThenInclude(package => package.Items)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<Fulfillment.Domain.Entities.FulfillmentRecord>>
        GetByRequisitionIdsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
    {
        return await _db.FulfillmentRecords
            .Include(record => record.Items)
            .Include(record => record.Events)
            .Include(record => record.PickingRecords)
            .Include(record => record.Packages)
                .ThenInclude(package => package.Items)
            .AsNoTracking()
            .Where(record => requisitionIds.Contains(record.RequisitionId))
            .ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _db.SaveChangesAsync(cancellationToken);
    }
}

internal sealed class SingleAccessContextProvider(AccessContext? accessContext)
    : IAccessContextProvider
{
    public Task<AccessContext?> GetAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(accessContext);
    }
}

internal sealed class FakeFulfillmentProcessingDepartment(Guid? departmentId)
    : IProcessingDepartmentDirectory
{
    public Task<Guid?> GetProcessingDepartmentIdAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(departmentId);
    }
}

internal sealed class FakeFulfillmentRequisitionSource : IFulfillmentRequisitionSource
{
    public Dictionary<Guid, FulfillmentRequisitionSource> Requisitions { get; } = [];

    public Task<IReadOnlyCollection<FulfillmentRequisitionSource>>
        GetApprovedRequisitionsAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyCollection<FulfillmentRequisitionSource>>(
            Requisitions.Values
                .Where(requisition =>
                    requisition.Status is "Approved" or "FulfillmentInProgress")
                .ToArray());
    }

    public Task<FulfillmentRequisitionSource?> GetRequisitionAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        Requisitions.TryGetValue(requisitionId, out var requisition);
        return Task.FromResult(requisition);
    }
}

internal sealed class FakeFulfillmentApprovals : IFulfillmentApprovalLookup
{
    public Dictionary<Guid, FulfillmentApprovalInfo> Approvals { get; } = [];

    public Task<IReadOnlyDictionary<Guid, FulfillmentApprovalInfo>> GetApprovalsAsync(
        IReadOnlyCollection<Guid> requisitionIds,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyDictionary<Guid, FulfillmentApprovalInfo>>(
            Approvals
                .Where(pair => requisitionIds.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value));
    }
}

internal sealed class FakeFulfillmentOrganization : IFulfillmentOrganizationDirectory
{
    public Dictionary<Guid, FulfillmentDepartmentInfo> Departments { get; } = [];
    public Dictionary<Guid, FulfillmentEmployeeInfo> Employees { get; } = [];

    public Guid AddDepartment(string code, string name)
    {
        var id = Guid.NewGuid();
        Departments[id] = new FulfillmentDepartmentInfo(id, code, name, true);
        return id;
    }

    public Guid AddEmployee(
        Guid departmentId,
        string number,
        string firstName,
        string lastName)
    {
        var id = Guid.NewGuid();
        Employees[id] = new FulfillmentEmployeeInfo(
            id, number, $"{firstName} {lastName}", departmentId, true);
        return id;
    }

    public Task<IReadOnlyDictionary<Guid, FulfillmentDepartmentInfo>> GetDepartmentsAsync(
        IReadOnlyCollection<Guid> departmentIds,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyDictionary<Guid, FulfillmentDepartmentInfo>>(
            Departments
                .Where(pair => departmentIds.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    public Task<IReadOnlyDictionary<Guid, FulfillmentEmployeeInfo>> GetEmployeesAsync(
        IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyDictionary<Guid, FulfillmentEmployeeInfo>>(
            Employees
                .Where(pair => employeeIds.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value));
    }
}

internal sealed class FakeFulfillmentInventory : IFulfillmentInventoryService
{
    public Dictionary<Guid, FulfillmentWarehouseInfo> Warehouses { get; } = [];
    public Dictionary<Guid, FulfillmentStorageLocationInfo> Locations { get; } = [];
    public Dictionary<Guid, FulfillmentInventoryItemInfo> Items { get; } = [];
    private readonly Dictionary<Guid, decimal> _available = [];

    public Guid AddWarehouse(string code, string name)
    {
        var id = Guid.NewGuid();
        Warehouses[id] = new FulfillmentWarehouseInfo(id, code, name, true);
        return id;
    }

    public Guid AddLocation(Guid warehouseId, string code, string name)
    {
        var id = Guid.NewGuid();
        var warehouse = Warehouses[warehouseId];
        Locations[id] = new FulfillmentStorageLocationInfo(
            id, warehouseId, warehouse.Code, warehouse.Name, code, name, true);
        return id;
    }

    public void SetAvailableAt(Guid locationId, decimal quantity)
    {
        _available[locationId] = quantity;
    }

    public decimal AvailableAt(Guid locationId) =>
        _available.GetValueOrDefault(locationId);

    public Task<IReadOnlyCollection<FulfillmentWarehouseInfo>> GetWarehousesAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyCollection<FulfillmentWarehouseInfo>>(
            Warehouses.Values.ToArray());
    }

    public Task<FulfillmentWarehouseInfo?> GetWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default)
    {
        Warehouses.TryGetValue(warehouseId, out var warehouse);
        return Task.FromResult(warehouse);
    }

    public Task<IReadOnlyCollection<FulfillmentStorageLocationInfo>>
        GetStorageLocationsAsync(
            Guid warehouseId,
            CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyCollection<FulfillmentStorageLocationInfo>>(
            Locations.Values
                .Where(location => location.WarehouseId == warehouseId)
                .ToArray());
    }

    public Task<FulfillmentStorageLocationInfo?> GetStorageLocationAsync(
        Guid storageLocationId,
        CancellationToken cancellationToken = default)
    {
        Locations.TryGetValue(storageLocationId, out var location);
        return Task.FromResult(location);
    }

    public Task<IReadOnlyDictionary<Guid, FulfillmentInventoryItemInfo>> GetItemsAsync(
        IReadOnlyCollection<Guid> inventoryItemIds,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyDictionary<Guid, FulfillmentInventoryItemInfo>>(
            Items
                .Where(pair => inventoryItemIds.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    public Task<FulfillmentItemAvailability> GetAvailabilityAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        var balances = Locations.Values
            .Select(location => new FulfillmentLocationBalanceInfo(
                location.WarehouseId,
                location.StorageLocationId,
                _available.GetValueOrDefault(location.StorageLocationId)))
            .ToArray();

        return Task.FromResult(new FulfillmentItemAvailability(
            inventoryItemId,
            balances.Sum(balance => balance.QuantityOnHand),
            balances));
    }
}

internal sealed class FakeReceivingDeliverySource : IReceivingDeliverySource
{
    public List<ReceivingDelivery> Dispatched { get; } = [];

    public Task<IReadOnlyList<ReceivingDelivery>> GetDispatchedAsync(
        CancellationToken token, Guid? requisitionId = null) =>
        Task.FromResult<IReadOnlyList<ReceivingDelivery>>(
            Dispatched.Where(row => requisitionId is null || row.RequisitionId == requisitionId).ToArray());

    public Task<ReceivingDelivery?> GetByIdAsync(
        Guid id,
        CancellationToken token) =>
        Task.FromResult<ReceivingDelivery?>(
            Dispatched.FirstOrDefault(delivery => delivery.Id == id));

    public Task<ReceivingIssuance?> GetIssuanceAsync(
        Guid id,
        CancellationToken token) =>
        Task.FromResult<ReceivingIssuance?>(null);

    public Task<IReadOnlyList<ReceivingEmployee>> GetActiveReceiversAsync(
        CancellationToken token) =>
        Task.FromResult<IReadOnlyList<ReceivingEmployee>>([]);
}

internal sealed class FakeFulfillmentDeliveryLookup : IFulfillmentDeliveryLookup
{
    public Dictionary<Guid, FulfillmentDeliveryProgress> Deliveries { get; } = [];

    public Task<IReadOnlyCollection<FulfillmentDeliveryProgress>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyCollection<FulfillmentDeliveryProgress>>(
            Deliveries.Values.ToArray());
    }

    public Task<IReadOnlyCollection<FulfillmentDeliveryProgress>>
        GetByRequisitionIdsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyCollection<FulfillmentDeliveryProgress>>(
            Deliveries.Values
                .Where(delivery => requisitionIds.Contains(delivery.RequisitionId))
                .ToArray());
    }
}

internal sealed class FakeFulfillmentDashboardInventorySource
    : IFulfillmentDashboardInventorySource
{
    public Guid? LastRequestingDepartmentId { get; private set; }
    public int CallCount { get; private set; }

    public FulfillmentDashboardInventoryResponse Response { get; set; } =
        new(
            TotalItems: 0,
            TotalStockBalances: 0,
            LowStockItems: 0,
            OutOfStockItems: 0,
            TotalQuantityOnHand: 0m,
            RecentStockMovements: [],
            RecentRequisitions: []);

    public Task<FulfillmentDashboardInventoryResponse> GetAsync(
        Guid? requestingDepartmentId,
        CancellationToken cancellationToken = default)
    {
        CallCount++;
        LastRequestingDepartmentId = requestingDepartmentId;
        return Task.FromResult(Response);
    }
}

internal sealed class FakeFulfillmentIssuanceUnitOfWork
    : IFulfillmentIssuanceUnitOfWork
{
    public Task<T> ExecuteAsync<T>(
        Guid requisitionId,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        return operation(cancellationToken);
    }
}

internal sealed class FakeFulfillmentIssuanceGateway : IFulfillmentIssuanceGateway
{
    public int CallCount { get; private set; }
    public List<Guid> RequestIds { get; } = [];
    public Dictionary<Guid, FulfillmentIssuanceResult> Results { get; } = [];
    public Exception? Failure { get; set; }

    public Task<FulfillmentIssuanceResult> IssueAsync(
        Guid requisitionId,
        Guid issuedByEmployeeId,
        Guid requestId,
        IReadOnlyCollection<FulfillmentIssuanceLineRequest> lines,
        string? remarks,
        CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
            throw Failure;

        if (Results.TryGetValue(requestId, out var existing))
            return Task.FromResult(existing);

        CallCount++;
        RequestIds.Add(requestId);

        var result = new FulfillmentIssuanceResult(
            Guid.NewGuid(),
            $"ISS-202612-{CallCount:0000}",
            requisitionId,
            DateTime.UtcNow,
            "Issued",
            lines
                .Select(line => new FulfillmentIssuanceResultLine(
                    line.RequisitionItemId,
                    Guid.NewGuid(),
                    line.StorageLocationId,
                    line.QuantityIssued))
                .ToArray());

        Results[requestId] = result;
        return Task.FromResult(result);
    }

    public Task<IReadOnlyCollection<FulfillmentIssuanceHistoryItem>> GetHistoryAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var history = Results.Values
            .Where(result => result.RequisitionId == requisitionId)
            .Select(result => new FulfillmentIssuanceHistoryItem(
                result.IssuanceId,
                result.IssuanceNumber,
                result.IssuedAtUtc,
                result.Status,
                null,
                null,
                result.Lines))
            .ToArray();

        return Task.FromResult<IReadOnlyCollection<FulfillmentIssuanceHistoryItem>>(history);
    }
}
