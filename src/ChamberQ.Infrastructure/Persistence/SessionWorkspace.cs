using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Infrastructure.Persistence;

/// <summary>
/// Pessimistic lock per session (ADR-012): commands on one session run one at a time for a few
/// milliseconds, so a booking burst never makes the doctor's tap fail, and nothing overbooks.
/// </summary>
public sealed class SessionWorkspace(AppDbContext db) : ISessionWorkspace
{
    public Task<Result<T>> ExecuteAsync<T>(Guid sessionId, Func<ConsultationSession, Task<Result<T>>> action, CancellationToken ct) =>
        db.InTransactionAsync(async tx =>
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM consultation_sessions WHERE id = {sessionId} FOR UPDATE", ct);
            var session = await db.Sessions.Include(s => s.Entries).SingleOrDefaultAsync(s => s.Id == sessionId, ct);
            if (session is null)
            {
                return QueueErrors.SessionNotFound;
            }

            var result = await action(session);
            if (!result.IsSuccess)
            {
                await tx.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                return result;
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return result;
        }, ct);
}
