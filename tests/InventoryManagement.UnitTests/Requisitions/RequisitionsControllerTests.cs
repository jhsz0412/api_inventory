using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Presentation.Controllers;

namespace InventoryManagement.UnitTests.Requisitions;

public class RequisitionsControllerTests
{
    [Fact]
    public async Task Create_UsesEmployeeIdFromAuthenticatedUser()
    {
        // Arrange
        var authenticatedEmployeeId = Guid.NewGuid();
        var service = new CapturingRequisitionService();
        var controller = CreateController(service, authenticatedEmployeeId);

        var request = new CreateRequisitionRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Office supplies");

        // Act
        var result = await controller.Create(request, CancellationToken.None);

        // Assert
        Assert.IsType<CreatedAtActionResult>(result.Result);
        Assert.Equal(authenticatedEmployeeId, service.CapturedRequesterId);
    }

    [Fact]
    public async Task Create_ReturnsUnauthorizedWithoutEmployeeClaim()
    {
        // Arrange
        var service = new CapturingRequisitionService();
        var controller = CreateController(service, employeeId: null);

        var request = new CreateRequisitionRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Office supplies");

        // Act
        var result = await controller.Create(request, CancellationToken.None);

        // Assert
        Assert.IsType<UnauthorizedResult>(result.Result);
        Assert.Null(service.CapturedRequesterId);
    }

    [Fact]
    public async Task Create_OtherDepartment_ReturnsForbidden()
    {
        // Arrange
        var service = new CapturingRequisitionService
        {
            CreateException = new UnauthorizedAccessException(
                "A requisition can only be created for your own department.")
        };
        var controller = CreateController(service, Guid.NewGuid());

        var request = new CreateRequisitionRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Other department requisition");

        // Act
        var result = await controller.Create(request, CancellationToken.None);

        // Assert
        var forbidden = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(403, forbidden.StatusCode);

        var message = Assert.IsType<string>(
            forbidden.Value!.GetType().GetProperty("message")!.GetValue(
                forbidden.Value));
        Assert.Contains("own department", message);
    }

    private static RequisitionsController CreateController(
        IRequisitionService service,
        Guid? employeeId,
        IRequisitionIssuanceService? issuanceService = null)
    {
        Claim[] claims = employeeId.HasValue
            ? [new Claim("employeeId", employeeId.Value.ToString())]
            : [];

        var identity = new ClaimsIdentity(claims, "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        return new RequisitionsController(
            service,
            issuanceService ?? new FakeRequisitionIssuanceService())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = principal }
            }
        };
    }

    [Fact]
    public async Task Fulfill_RejectsWhenWarehouseIssuanceAlreadyExists()
    {
        // Arrange
        var service = new CapturingRequisitionService();
        var issuanceService = new FakeRequisitionIssuanceService
        {
            HasIssuedDocument = true
        };
        var controller = CreateController(
            service,
            Guid.NewGuid(),
            issuanceService);

        // Act
        var result = await controller.Fulfill(
            Guid.NewGuid(),
            CancellationToken.None);

        // Assert
        var badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
        var message = Assert.IsType<string>(
            badRequest.Value!.GetType().GetProperty("message")!.GetValue(
                badRequest.Value));
        Assert.Contains("already been issued", message);
    }

    private sealed class FakeRequisitionIssuanceService
        : IRequisitionIssuanceService
    {
        public bool HasIssuedDocument { get; set; }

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

        public Task<bool> HasIssuedDocumentAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(HasIssuedDocument);
    }

    [Fact]
    public async Task Fulfill_UnknownRequisition_ReturnsNotFound()
    {
        // Arrange
        var service = new CapturingRequisitionService
        {
            FulfillResult = () => Task.FromResult<RequisitionResponse?>(null)
        };
        var controller = CreateController(service, Guid.NewGuid());

        // Act
        var result = await controller.Fulfill(
            Guid.NewGuid(),
            CancellationToken.None);

        // Assert
        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public async Task Fulfill_LegacyFulfillment_ReturnsBadRequestWithIssuanceGuidance()
    {
        // Arrange
        var service = new CapturingRequisitionService
        {
            FulfillResult = () => Task.FromException<RequisitionResponse?>(
                new InvalidOperationException(
                    "Direct requisition fulfillment is no longer supported " +
                    "because stock must be issued from a specific storage " +
                    "location. Create a warehouse issuance for this requisition " +
                    "instead."))
        };
        var controller = CreateController(service, Guid.NewGuid());

        // Act
        var result = await controller.Fulfill(
            Guid.NewGuid(),
            CancellationToken.None);

        // Assert
        var badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
        var message = Assert.IsType<string>(
            badRequest.Value!.GetType().GetProperty("message")!.GetValue(
                badRequest.Value));
        Assert.Contains("warehouse issuance", message);
    }

    [Fact]
    public async Task AddItems_PassesEveryItemToService()
    {
        // Arrange
        var service = new CapturingRequisitionService();
        var controller = CreateController(service, Guid.NewGuid());
        var request = new AddRequisitionItemsRequest(
        [
            new AddRequisitionItemRequest(
                Guid.NewGuid(), Guid.NewGuid(), 2m, "First"),
            new AddRequisitionItemRequest(
                Guid.NewGuid(), Guid.NewGuid(), 3m, null),
        ]);

        // Act
        var result = await controller.AddItems(
            Guid.NewGuid(),
            request,
            CancellationToken.None);

        // Assert
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.IsType<RequisitionResponse>(ok.Value);
        Assert.Equal(2, service.CapturedAddItemsRequest?.Items.Count);
    }

    private sealed class CapturingRequisitionService : IRequisitionService
    {
        public Guid? CapturedRequesterId { get; private set; }

        public AddRequisitionItemsRequest? CapturedAddItemsRequest { get; private set; }

        public Exception? CreateException { get; set; }

        public Func<Task<RequisitionResponse?>>? FulfillResult { get; set; }

        public Task<RequisitionResponse> CreateAsync(
            CreateRequisitionRequest request,
            Guid requestedByEmployeeId,
            CancellationToken cancellationToken = default)
        {
            if (CreateException is not null)
                return Task.FromException<RequisitionResponse>(CreateException);

            CapturedRequesterId = requestedByEmployeeId;

            return Task.FromResult(new RequisitionResponse(
                Guid.NewGuid(),
                "CS-26-12-001",
                requestedByEmployeeId,
                request.DepartmentId,
                request.FiscalYearId,
                DateTime.UtcNow,
                request.Purpose,
                "Draft",
                []));
        }

        public Task<RequisitionResponse?> ChangeReceivedByAsync(
            Guid requisitionId,
            UpdateRequisitionReceivedByRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> GetByIdForIntegrationAsync(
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
            CancellationToken cancellationToken = default)
        {
            CapturedAddItemsRequest = request;

            return Task.FromResult<RequisitionResponse?>(new RequisitionResponse(
                requisitionId,
                "CS-26-12-001",
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                DateTime.UtcNow,
                "Office supplies",
                "Draft",
                []));
        }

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
            Guid requisitionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> CancelAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequisitionResponse?> FulfillAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
        {
            return FulfillResult is null
                ? throw new NotSupportedException()
                : FulfillResult();
        }

        public Task<RequisitionResponse?> MarkFulfilledAfterDeliveryAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
