namespace Requisitions.Application.Contracts;

public interface IDeliveryReturnScope
{
    Task<bool> HasDeliveryAsync(Guid issuanceId, CancellationToken cancellationToken);
}
