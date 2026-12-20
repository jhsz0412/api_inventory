using BuildingBlocks.Application.Security;
using global::Delivery.Application.Contracts;
using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using InventoryManagement.Api.Integrations;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using DeliveryStatus = Delivery.Domain.Enums.DeliveryStatus;
using RecordingDeliveryNotificationSink = InventoryManagement.UnitTests.Delivery.RecordingDeliveryNotificationSink;

namespace InventoryManagement.UnitTests.Notifications;

/// <summary>
/// Verifies the delivery dispatch orchestration emits fulfillment and recovery
/// notifications only when requisition fulfillment actually transitions to
/// Fulfilled. Linked deliveries leave fulfillment to the issuance workflow,
/// replaying an already-fulfilled recovery stays silent, and a notification
/// failure never fails an operation that has already committed.
/// </summary>
public class DeliveryDispatchServiceTests
{
    [Fact]
    public async Task DispatchAsync_UnlinkedDelivery_RaisesRequisitionFulfilledNotification()
    {
        var fixture = CreateUnlinkedDispatch();

        var delivery = await fixture.Workflow.DispatchAsync(fixture.DeliveryId);

        Assert.Equal(DeliveryStatus.Dispatched, delivery.Status);
        var notification = Assert.Single(fixture.Sink.Notifications);
        Assert.Equal(DeliveryNotificationKind.RequisitionFulfilled, notification.Kind);
        Assert.Equal(fixture.Delivery.Id, notification.DeliveryId);
        Assert.Equal(fixture.Delivery.RequisitionId, notification.RequisitionId);
        Assert.Equal(fixture.Delivery.DeliveryNumber, notification.DeliveryNumber);
        Assert.Equal(fixture.DispatcherEmployeeId, notification.ActorEmployeeId);
        Assert.Null(notification.Detail);
        Assert.Equal(1, fixture.RequisitionService.MarkFulfilledCalls);
    }

    [Fact]
    public async Task DispatchAsync_RequisitionAlreadyFulfilled_DoesNotRaiseFulfilledNotification()
    {
        var fixture = CreateUnlinkedDispatch(
            requisitionBefore: "Fulfilled",
            requisitionAfter: "Fulfilled");

        await fixture.Workflow.DispatchAsync(fixture.DeliveryId);

        Assert.Empty(fixture.Sink.Notifications);
        Assert.Equal(1, fixture.RequisitionService.MarkFulfilledCalls);
    }

    [Fact]
    public async Task DispatchAsync_LinkedDelivery_DoesNotMarkFulfilledOrNotifyFulfilled()
    {
        var delivery = CreateDelivery(fulfillmentLinked: true);
        var deliveryService = new FakeDeliveryService(delivery);
        var requisitionService = new FakeRequisitionService("Approved", "Fulfilled");
        var issuanceService = new FakeIssuanceService(hasIssuedDocument: true);
        var sink = new RecordingDeliveryNotificationSink();
        var workflow = new DeliveryDispatchService(
            deliveryService,
            requisitionService,
            issuanceService,
            sink);

        await workflow.DispatchAsync(delivery.Id);

        Assert.Equal(1, deliveryService.DispatchCalls);
        Assert.Equal(0, requisitionService.MarkFulfilledCalls);
        Assert.Empty(sink.Notifications);
    }

    [Fact]
    public async Task DispatchAsync_RequisitionMissing_ThrowsAndRaisesNoNotification()
    {
        var fixture = CreateUnlinkedDispatch(
            requisitionBefore: "Approved",
            requisitionAfter: null);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Workflow.DispatchAsync(fixture.DeliveryId));

        Assert.Empty(fixture.Sink.Notifications);
    }

    [Fact]
    public async Task DispatchAsync_NotificationFailure_DoesNotFailCommittedDispatch()
    {
        var fixture = CreateUnlinkedDispatch(
            sink: new RecordingDeliveryNotificationSink
            {
                Failure = new InvalidOperationException("Notification down.")
            });

        var delivery = await fixture.Workflow.DispatchAsync(fixture.DeliveryId);

        Assert.Equal(DeliveryStatus.Dispatched, delivery.Status);
        Assert.Equal(1, fixture.RequisitionService.MarkFulfilledCalls);
        Assert.Equal(1, fixture.Sink.AttemptCount);
    }

    [Fact]
    public async Task RecoverRequisitionFulfillmentAsync_Transition_RaisesRecoveryNotification()
    {
        var recovery = CreateRecovery(
            requisitionBefore: "FulfillmentInProgress",
            requisitionAfter: "Fulfilled");

        var recovered = await recovery.Workflow.RecoverRequisitionFulfillmentAsync(
            recovery.DeliveryId);

        Assert.True(recovered);
        var notification = Assert.Single(recovery.Sink.Notifications);
        Assert.Equal(DeliveryNotificationKind.FulfillmentRecovered, notification.Kind);
        Assert.Equal(recovery.Delivery.Id, notification.DeliveryId);
        Assert.Equal(recovery.Delivery.RequisitionId, notification.RequisitionId);
        Assert.Equal(recovery.Delivery.DeliveryNumber, notification.DeliveryNumber);
        Assert.Equal(recovery.ActorEmployeeId, notification.ActorEmployeeId);
        Assert.Null(notification.Detail);
    }

    [Fact]
    public async Task RecoverRequisitionFulfillmentAsync_AlreadyFulfilled_IsSilent()
    {
        var recovery = CreateRecovery(
            requisitionBefore: "Fulfilled",
            requisitionAfter: "Fulfilled");

        var recovered = await recovery.Workflow.RecoverRequisitionFulfillmentAsync(
            recovery.DeliveryId);

        Assert.True(recovered);
        Assert.Empty(recovery.Sink.Notifications);
    }

    [Fact]
    public async Task RecoverRequisitionFulfillmentAsync_MissingRequisition_ReturnsFalseSilently()
    {
        var recovery = CreateRecovery(
            requisitionBefore: "FulfillmentInProgress",
            requisitionAfter: null);

        var recovered = await recovery.Workflow.RecoverRequisitionFulfillmentAsync(
            recovery.DeliveryId);

        Assert.False(recovered);
        Assert.Empty(recovery.Sink.Notifications);
    }

    [Fact]
    public async Task RecoverRequisitionFulfillmentAsync_LinkedDelivery_IsRejected()
    {
        var delivery = CreateDelivery(
            fulfillmentLinked: true,
            status: DeliveryStatus.Dispatched);
        var workflow = new DeliveryDispatchService(
            new FakeDeliveryService(delivery),
            new FakeRequisitionService("Approved", "Fulfilled"),
            new FakeIssuanceService(hasIssuedDocument: false),
            new RecordingDeliveryNotificationSink());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => workflow.RecoverRequisitionFulfillmentAsync(delivery.Id));
    }

    [Fact]
    public async Task RecoverRequisitionFulfillmentAsync_UndispatchedDelivery_IsRejected()
    {
        var delivery = CreateDelivery(
            fulfillmentLinked: false,
            status: DeliveryStatus.ReadyForDispatch);
        var sink = new RecordingDeliveryNotificationSink();
        var workflow = new DeliveryDispatchService(
            new FakeDeliveryService(delivery),
            new FakeRequisitionService("Approved", "Fulfilled"),
            new FakeIssuanceService(hasIssuedDocument: false),
            sink);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => workflow.RecoverRequisitionFulfillmentAsync(delivery.Id));

        Assert.Empty(sink.Notifications);
    }

    [Fact]
    public async Task RecoverRequisitionFulfillmentAsync_NotificationFailure_DoesNotFailRecovery()
    {
        var recovery = CreateRecovery(
            requisitionBefore: "Approved",
            requisitionAfter: "Fulfilled",
            sink: new RecordingDeliveryNotificationSink
            {
                Failure = new InvalidOperationException("Notification down.")
            });

        var recovered = await recovery.Workflow.RecoverRequisitionFulfillmentAsync(
            recovery.DeliveryId);

        Assert.True(recovered);
        Assert.Equal(1, recovery.Sink.AttemptCount);
        Assert.Equal(
            "Fulfilled",
            recovery.RequisitionService.LastReturnedStatus);
    }

    private static DeliveryDispatchFixture CreateUnlinkedDispatch(
        string requisitionBefore = "Approved",
        string? requisitionAfter = "Fulfilled",
        RecordingDeliveryNotificationSink? sink = null)
    {
        var delivery = CreateDelivery(fulfillmentLinked: false);
        var dispatched = Copy(delivery, DeliveryStatus.Dispatched);
        var deliveryService = new FakeDeliveryService(delivery, dispatched);
        var requisitionService = new FakeRequisitionService(
            requisitionBefore,
            requisitionAfter);
        var issuanceService = new FakeIssuanceService(hasIssuedDocument: false);
        sink ??= new RecordingDeliveryNotificationSink();
        var workflow = new DeliveryDispatchService(
            deliveryService,
            requisitionService,
            issuanceService,
            sink,
            new FixedAccessContextProvider(CreateAccess(dispatched.DispatchedByEmployeeId)));

        return new DeliveryDispatchFixture(
            workflow,
            delivery,
            requisitionService,
            sink,
            dispatched.DispatchedByEmployeeId!.Value);
    }

    private static RecoveryFixture CreateRecovery(
        string requisitionBefore,
        string? requisitionAfter,
        RecordingDeliveryNotificationSink? sink = null)
    {
        var delivery = CreateDelivery(
            fulfillmentLinked: false,
            status: DeliveryStatus.Dispatched);
        var actorEmployeeId = Guid.NewGuid();
        var requisitionService = new FakeRequisitionService(
            requisitionBefore,
            requisitionAfter);
        sink ??= new RecordingDeliveryNotificationSink();
        var workflow = new DeliveryDispatchService(
            new FakeDeliveryService(delivery),
            requisitionService,
            new FakeIssuanceService(hasIssuedDocument: false),
            sink,
            new FixedAccessContextProvider(CreateAccess(actorEmployeeId)));

        return new RecoveryFixture(
            workflow,
            delivery,
            requisitionService,
            sink,
            actorEmployeeId);
    }

    private static DeliveryResponse CreateDelivery(
        bool fulfillmentLinked,
        DeliveryStatus status = DeliveryStatus.ReadyForDispatch)
    {
        var employeeId = Guid.NewGuid();

        return new DeliveryResponse
        {
            Id = Guid.NewGuid(),
            DeliveryNumber = "DEL-20261220-0001",
            RequisitionId = Guid.NewGuid(),
            IssuanceId = fulfillmentLinked ? Guid.NewGuid() : null,
            Status = status,
            PreparedByEmployeeId = employeeId,
            ReadyForDispatchByEmployeeId = employeeId,
            DispatchedByEmployeeId = status == DeliveryStatus.Dispatched
                ? employeeId
                : null,
            DispatchedAtUtc = status == DeliveryStatus.Dispatched
                ? DateTime.UtcNow
                : null
        };
    }

    private static DeliveryResponse Copy(
        DeliveryResponse source,
        DeliveryStatus status) =>
        new()
        {
            Id = source.Id,
            DeliveryNumber = source.DeliveryNumber,
            RequisitionId = source.RequisitionId,
            IssuanceId = source.IssuanceId,
            Status = status,
            PreparedByEmployeeId = source.PreparedByEmployeeId,
            ReadyForDispatchByEmployeeId = source.ReadyForDispatchByEmployeeId,
            DispatchedByEmployeeId = source.PreparedByEmployeeId,
            DispatchedAtUtc = DateTime.UtcNow
        };

    private static AccessContext CreateAccess(Guid? employeeId) =>
        new(
            Guid.NewGuid(),
            employeeId is Guid id && id != Guid.Empty ? id : Guid.NewGuid(),
            Guid.NewGuid(),
            ["deliveries.read", "deliveries.recover"]);

    private sealed record DeliveryDispatchFixture(
        DeliveryDispatchService Workflow,
        DeliveryResponse Delivery,
        FakeRequisitionService RequisitionService,
        RecordingDeliveryNotificationSink Sink,
        Guid DispatcherEmployeeId)
    {
        public Guid DeliveryId => Delivery.Id;
    }

    private sealed record RecoveryFixture(
        DeliveryDispatchService Workflow,
        DeliveryResponse Delivery,
        FakeRequisitionService RequisitionService,
        RecordingDeliveryNotificationSink Sink,
        Guid ActorEmployeeId)
    {
        public Guid DeliveryId => Delivery.Id;
    }

    private sealed class FakeDeliveryService(
        DeliveryResponse delivery,
        DeliveryResponse? dispatched = null) : IDeliveryService
    {
        public int DispatchCalls { get; private set; }

        public Task<DeliveryResponse?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<DeliveryResponse?>(id == delivery.Id ? delivery : null);

        public Task<DeliveryResponse> DispatchAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            DispatchCalls++;
            return Task.FromResult(dispatched ?? delivery);
        }

        public Task<bool> CanAccessAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DeliveryResponse> CreateAsync(
            CreateDeliveryRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DeliveryResponse> UpdatePreparationAsync(
            Guid id,
            DeliveryPreparationRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<DeliveryResponse>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<DeliveryIssuanceOption>> GetEligibleIssuancesAsync(
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DeliveryIssuanceAvailability> GetIssuanceAvailabilityAsync(
            Guid issuanceId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DeliveryResponse> MarkReadyForDispatchAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task CancelAsync(
            Guid id,
            string? remarks = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeIssuanceService(bool hasIssuedDocument)
        : IRequisitionIssuanceService
    {
        public Task<bool> HasIssuedDocumentAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(hasIssuedDocument);

        public Task<RequisitionIssuanceDetailResponse> CreateAsync(
            Guid requisitionId,
            CreateRequisitionIssuanceRequest request,
            Guid issuedByEmployeeId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<RequisitionIssuanceResponse>>
            GetByRequisitionIdAsync(
                Guid requisitionId,
                CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionIssuanceDetailResponse?> GetByIdAsync(
            Guid issuanceId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionIssuanceDetailResponse?>
            GetByIdForIntegrationAsync(
                Guid issuanceId,
                CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeRequisitionService(
        string beforeStatus,
        string? afterStatus) : IRequisitionService
    {
        public int MarkFulfilledCalls { get; private set; }

        public string? LastReturnedStatus { get; private set; }

        public Task<RequisitionResponse?> GetByIdForIntegrationAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<RequisitionResponse?>(
                CreateRequisition(id, beforeStatus));

        public Task<RequisitionResponse?> MarkFulfilledAfterDeliveryAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
        {
            MarkFulfilledCalls++;
            LastReturnedStatus = afterStatus;
            return Task.FromResult<RequisitionResponse?>(
                afterStatus is null
                    ? null
                    : CreateRequisition(requisitionId, afterStatus));
        }

        private static RequisitionResponse CreateRequisition(
            Guid id,
            string status) =>
            new(
                id,
                "CS-26-12-001",
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                DateTime.UtcNow,
                "Office supplies",
                status,
                []);

        public Task<RequisitionResponse> CreateAsync(
            CreateRequisitionRequest request,
            Guid requestedByEmployeeId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> ChangeReceivedByAsync(
            Guid requisitionId,
            UpdateRequisitionReceivedByRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> IsWritableByCurrentUserAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<RequisitionResponse>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<RequisitionResponse>>
            GetAllForIntegrationAsync(
                CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> AddItemAsync(
            Guid requisitionId,
            AddRequisitionItemRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> AddItemsAsync(
            Guid requisitionId,
            AddRequisitionItemsRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> UpdateItemAsync(
            Guid requisitionId,
            Guid requisitionItemId,
            UpdateRequisitionItemRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> RemoveItemAsync(
            Guid requisitionId,
            Guid requisitionItemId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> SubmitAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> ApproveAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> RejectAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> ReturnForRevisionAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> CancelAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> FulfillAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FixedAccessContextProvider(AccessContext? access)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(access);
    }
}
