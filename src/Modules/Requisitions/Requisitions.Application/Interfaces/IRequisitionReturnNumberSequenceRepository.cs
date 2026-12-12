namespace Requisitions.Application.Interfaces;

public interface IRequisitionReturnNumberSequenceRepository
{
    Task<int> GetNextMonthlySequenceAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default);
}
