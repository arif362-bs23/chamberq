using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ChamberQ.Infrastructure.Persistence;

public static class DbTransactions
{
    /// <summary>
    /// Runs <paramref name="work"/> in a transaction inside the connection-resilience strategy, so a
    /// transient failure retries the whole unit. The work decides whether to commit or roll back.
    /// </summary>
    public static Task<T> InTransactionAsync<T>(this AppDbContext db, Func<IDbContextTransaction, Task<T>> work, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            return await work(tx);
        });
}
