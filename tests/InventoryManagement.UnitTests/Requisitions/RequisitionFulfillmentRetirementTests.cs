namespace InventoryManagement.UnitTests.Requisitions;

public class RequisitionFulfillmentRetirementTests
{
    [Fact]
    public async Task FulfillAsync_LegacyPath_IsRejectedWithoutChangingState()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();
        var requisition = await app.CreateDraftAsync();

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.FulfillAsync(requisition.Id));

        // Assert: the caller is directed to the warehouse issuance workflow
        // and the requisition keeps its original state.
        Assert.Contains("warehouse issuance", exception.Message);

        var reloaded = await app.Service.GetByIdAsync(requisition.Id);

        Assert.NotNull(reloaded);
        Assert.Equal("Draft", reloaded.Status);
        Assert.Empty(reloaded.Items);
    }

    [Fact]
    public async Task FulfillAsync_UnknownRequisition_ReturnsNull()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        // Act
        var result = await app.Service.FulfillAsync(Guid.NewGuid());

        // Assert
        Assert.Null(result);
    }
}
