using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace InventoryManagement.UnitTests.Requisitions;

public class RequisitionNumberingTests
{
    [Fact]
    public async Task CreateAsync_AssignsSequentialOfficialRisNumbers()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        var utcNow = DateTime.UtcNow;
        var prefix = $"CS-{utcNow.Year % 100:D2}-{utcNow.Month:D2}";

        // Act
        var first = await app.CreateDraftAsync();
        var second = await app.CreateDraftAsync();
        var third = await app.CreateDraftAsync();

        // Assert
        Assert.Equal($"{prefix}-001", first.RequisitionNumber);
        Assert.Equal($"{prefix}-002", second.RequisitionNumber);
        Assert.Equal($"{prefix}-003", third.RequisitionNumber);
    }

    [Fact]
    public async Task CreateAsync_AssignsNumberToDraftRequisitions()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        // Act
        var draft = await app.CreateDraftAsync();

        // Assert
        Assert.Equal(RequisitionStatus.Draft.ToString(), draft.Status);
        Assert.Matches(@"^CS-[0-9]{2}-[0-9]{2}-[0-9]{3}$", draft.RequisitionNumber);
    }

    [Fact]
    public async Task GetNextMonthlySequenceAsync_AdvancesIndependentlyOfRequisitions()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        var utcNow = DateTime.UtcNow;

        // Act - consume two numbers directly, then create a requisition to
        // prove the sequence is not derived from stored requisition rows.
        var first = await app.Repository.GetNextMonthlySequenceAsync(
            utcNow.Year, utcNow.Month);
        var second = await app.Repository.GetNextMonthlySequenceAsync(
            utcNow.Year, utcNow.Month);

        var draft = await app.CreateDraftAsync();

        // Assert
        Assert.Equal(1, first);
        Assert.Equal(2, second);
        Assert.EndsWith("-003", draft.RequisitionNumber);
    }

    [Fact]
    public async Task GetNextMonthlySequenceAsync_TracksMonthsIndependently()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        // Act
        var january = await app.Repository.GetNextMonthlySequenceAsync(2026, 1);
        var february = await app.Repository.GetNextMonthlySequenceAsync(2026, 2);
        var januaryAgain = await app.Repository.GetNextMonthlySequenceAsync(2026, 1);

        // Assert
        Assert.Equal(1, january);
        Assert.Equal(1, february);
        Assert.Equal(2, januaryAgain);
    }

    [Theory]
    [InlineData(2026, 12, 1, "CS-26-12-001")]
    [InlineData(2026, 1, 42, "CS-26-01-042")]
    [InlineData(2027, 6, 999, "CS-27-06-999")]
    public void FormatNumber_ProducesOfficialRisFormat(
        int year,
        int month,
        int sequence,
        string expected)
    {
        Assert.Equal(
            expected,
            RequisitionNumberSequence.FormatNumber(year, month, sequence));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void FormatNumber_RejectsSequenceOutsideThreeDigits(int sequence)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RequisitionNumberSequence.FormatNumber(2026, 12, sequence));
    }

    [Fact]
    public void GetNextNumber_StopsAtMonthlyMaximum()
    {
        // Arrange
        var sequence = new RequisitionNumberSequence(2026, 12);

        for (var number = 1;
             number <= RequisitionNumberSequence.MaximumMonthlyNumber;
             number++)
        {
            Assert.Equal(number, sequence.GetNextNumber());
        }

        // Act + Assert
        Assert.Throws<InvalidOperationException>(() => sequence.GetNextNumber());
    }

    [Fact]
    public void AssignRequisitionNumber_RejectsLegacyFormatForNewRequisitions()
    {
        // Arrange
        var requisition = new Requisition(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Legacy numbering is no longer assigned.");

        // Act + Assert
        Assert.Throws<ArgumentException>(
            () => requisition.AssignRequisitionNumber("REQ-202612-0001"));
    }

    [Fact]
    public void AssignRequisitionNumber_CanOnlyBeAssignedOnce()
    {
        // Arrange
        var requisition = new Requisition(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Single assignment.");

        requisition.AssignRequisitionNumber("CS-26-12-001");

        // Act + Assert
        Assert.Throws<InvalidOperationException>(
            () => requisition.AssignRequisitionNumber("CS-26-12-002"));
    }

    [Fact]
    public async Task StoredHistoricalNumbers_RemainRetrievableAndUnchanged()
    {
        // Arrange
        await using var app = await RequisitionTestApp.CreateAsync();

        var historical = new Requisition(
            app.RequesterId,
            app.DepartmentId,
            app.FiscalYearId,
            "Historical purchase request.");

        app.Db.Requisitions.Add(historical);

        await app.Db.SaveChangesAsync();

        // EF assigns legacy data directly, bypassing the new-number rule.
        app.Db.Entry(historical)
            .Property(requisition => requisition.RequisitionNumber)
            .CurrentValue = "REQ-202612-0001";

        await app.Db.SaveChangesAsync();

        // Act
        var response = await app.Service.GetByIdAsync(historical.Id);

        // Assert
        Assert.NotNull(response);
        Assert.Equal("REQ-202612-0001", response!.RequisitionNumber);
    }
}
