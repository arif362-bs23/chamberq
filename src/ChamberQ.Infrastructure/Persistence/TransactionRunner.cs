using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;

namespace ChamberQ.Infrastructure.Persistence;

public sealed class TransactionRunner(AppDbContext db) : ITransactionRunner
{
    public Task<Result<T>> RunAsync<T>(Func<Task<Result<T>>> work, CancellationToken ct) =>
        db.InTransactionAsync(async tx =>
        {
            var result = await work();
            if (result.IsSuccess)
            {
                await tx.CommitAsync(ct);
            }
            else
            {
                await tx.RollbackAsync(ct);
                db.ChangeTracker.Clear();
            }

            return result;
        }, ct);
}
