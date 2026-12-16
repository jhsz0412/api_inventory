namespace Approvals.Application.Interfaces;

/// <summary>
/// A database transaction owned by the repository, so the application layer can
/// group several saves that must succeed or fail together without referencing
/// Entity Framework Core.
///
/// Disposing without committing rolls the transaction back.
/// </summary>
public interface IApprovalsTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);
}
