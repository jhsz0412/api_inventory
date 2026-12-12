namespace Requisitions.Application.Interfaces;

public interface IRequisitionCorrectionNumberSequenceRepository
{
    Task<int> GetNextMonthlySequenceAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default);
}
