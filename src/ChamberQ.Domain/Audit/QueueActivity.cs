using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Audit;

/// <summary>
/// One thing that happened in a session's queue (booked, checked in, called, ended, skipped, paused…)
/// and who did it. Written in the same save as the change, so the history can't drift from the queue.
/// </summary>
public sealed class QueueActivity : ITenantOwned
{
    private QueueActivity() { }

    public QueueActivity(Guid tenantId, Guid sessionId, Guid? entryId, string type, Guid? actorUserId, DateTimeOffset occurredAt)
    {
        TenantId = tenantId;
        SessionId = sessionId;
        EntryId = entryId;
        Type = type;
        ActorUserId = actorUserId;
        OccurredAt = occurredAt;
    }

    public long Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid SessionId { get; private set; }
    public Guid? EntryId { get; private set; }
    public string Type { get; private set; } = string.Empty;
    public Guid? ActorUserId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
}
