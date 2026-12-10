using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Notifications;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Queue;

/// <summary>Reacts to one committed domain event from the outbox: refresh every screen, then notify people.</summary>
public sealed class QueueEventProcessor(
    QueueViewService views,
    IRealtimePublisher realtime,
    NotificationPlanner planner,
    NotificationDispatcher dispatcher)
{
    public async Task ProcessAsync(Guid outboxMessageId, IDomainEvent domainEvent, CancellationToken ct)
    {
        if (domainEvent is not ISessionEvent sessionEvent)
        {
            return;
        }

        var view = await views.GetPublicAsync(sessionEvent.SessionId, ct);
        if (view is not null)
        {
            await realtime.QueueUpdatedAsync(view, ct);
        }

        var intents = await planner.PlanAsync(sessionEvent, ct);
        await dispatcher.DispatchAsync(outboxMessageId, intents, ct);
    }
}

/// <summary>Re-broadcasts active sessions so expected times move even when nothing happens (late doctor, long consult).</summary>
public sealed class ActiveSessionBroadcaster(IAppDbContext db, QueueViewService views, IRealtimePublisher realtime)
{
    public async Task BroadcastAsync(CancellationToken ct)
    {
        var active = await db.Sessions.AsNoTracking().Include(s => s.Entries)
            .Where(s => s.Status == SessionStatus.Open || s.Status == SessionStatus.InProgress || s.Status == SessionStatus.Paused)
            .ToListAsync(ct);

        foreach (var session in active)
        {
            await realtime.QueueUpdatedAsync(views.BuildPublic(session), ct);
        }
    }
}
