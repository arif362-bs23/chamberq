using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Queue;

/// <summary>One patient's serial in a session. Only the session aggregate changes its state.</summary>
public sealed class QueueEntry : Entity, ITenantOwned
{
    private QueueEntry() { }

    internal QueueEntry(Guid tenantId, Guid sessionId, Guid patientId, int tokenNo, decimal position,
        EntrySource source, Guid bookedByUserId, DateTimeOffset now)
    {
        TenantId = tenantId;
        SessionId = sessionId;
        PatientId = patientId;
        TokenNo = tokenNo;
        Position = position;
        Source = source;
        BookedByUserId = bookedByUserId;
        BookedAt = now;
        Status = EntryStatus.Booked;
    }

    public Guid TenantId { get; private set; }
    public Guid SessionId { get; private set; }
    public Guid PatientId { get; private set; }
    public int TokenNo { get; private set; }
    public decimal Position { get; private set; }
    public EntryStatus Status { get; private set; }
    public EntrySource Source { get; private set; }
    public Guid BookedByUserId { get; private set; }
    public DateTimeOffset BookedAt { get; private set; }
    public DateTimeOffset? CheckedInAt { get; private set; }
    public DateTimeOffset? CalledAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public bool IsWaiting => Status is EntryStatus.Booked or EntryStatus.CheckedIn;

    public bool HoldsSerial => Status is not (EntryStatus.Cancelled or EntryStatus.NoShow);

    internal void MarkCalled(DateTimeOffset now)
    {
        Status = EntryStatus.Called;
        CalledAt = now;
    }

    internal TimeSpan Complete(DateTimeOffset now)
    {
        Status = EntryStatus.Completed;
        CompletedAt = now;
        return now - (CalledAt ?? now);
    }

    internal void CheckIn(DateTimeOffset now)
    {
        Status = EntryStatus.CheckedIn;
        CheckedInAt ??= now;
    }

    internal void Skip() => Status = EntryStatus.Skipped;

    internal void Requeue(decimal position, DateTimeOffset now)
    {
        Position = position;
        CheckIn(now);
    }

    internal void Cancel() => Status = EntryStatus.Cancelled;

    internal void MarkNoShow() => Status = EntryStatus.NoShow;
}
