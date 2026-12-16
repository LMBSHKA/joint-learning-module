using Application.Interfaces.Persistence;
using Microsoft.EntityFrameworkCore.Storage;

namespace Data.Persistence;

internal sealed class UnitOfWorkTransaction(IDbContextTransaction transaction) : IUnitOfWorkTransaction
{
    public Task CommitAsync(CancellationToken ct) => transaction.CommitAsync(ct);
    public Task RollbackAsync(CancellationToken ct) => transaction.RollbackAsync(ct);
    public ValueTask DisposeAsync() => transaction.DisposeAsync();
}
