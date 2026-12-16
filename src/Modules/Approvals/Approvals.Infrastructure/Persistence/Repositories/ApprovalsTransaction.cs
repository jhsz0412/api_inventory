using Approvals.Application.Interfaces;
using Microsoft.EntityFrameworkCore.Storage;

namespace Approvals.Infrastructure.Persistence.Repositories;

/// <summary>
/// Wraps a relational transaction so the application layer can group several
/// saves without referencing Entity Framework Core.
/// </summary>
internal sealed class ApprovalsTransaction(
    IDbContextTransaction transaction) : IApprovalsTransaction
{
    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        await transaction.CommitAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        // Disposing without committing rolls back, which is the behaviour the
        // caller relies on when an exception escapes a unit of work.
        await transaction.DisposeAsync();
    }
}

/// <summary>
/// Transaction stand-in for providers that do not support transactions (the
/// in-memory provider used by unit tests). Every save is already applied, so
/// there is nothing to commit or roll back.
/// </summary>
internal sealed class NoOpApprovalsTransaction : IApprovalsTransaction
{
    public Task CommitAsync(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
