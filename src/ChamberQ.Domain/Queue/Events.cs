using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Queue;

/// <summary>Every queue event belongs to one session; consumers recalculate that session's view.</summary>
public interface ISessionEvent : IDomainEvent
{
    Guid SessionId { get; }
}

public static class SessionEvents
{
    /// <summary>The serial an event is about, if any (session-wide events have none).</summary>
    public static Guid? EntryOf(ISessionEvent e) => e switch
    {
        SerialTaken x => x.EntryId,
        SerialCancelled x => x.EntryId,
        PatientCalled x => x.EntryId,
        ConsultationEnded x => x.EntryId,
        PatientSkipped x => x.EntryId,
        PatientRequeued x => x.EntryId,
        PatientCheckedIn x => x.EntryId,
        _ => null,
    };
}

public sealed record SerialTaken(Guid SessionId, Guid EntryId, Guid PatientId, int TokenNo, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record SerialCancelled(Guid SessionId, Guid EntryId, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record SessionStarted(Guid SessionId, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record SessionPaused(Guid SessionId, DateTimeOffset? ResumeExpectedAt, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record SessionResumed(Guid SessionId, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record SessionClosed(Guid SessionId, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record PatientCalled(Guid SessionId, Guid EntryId, Guid PatientId, int TokenNo, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record ConsultationEnded(Guid SessionId, Guid EntryId, Guid PatientId, int TokenNo, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record PatientSkipped(Guid SessionId, Guid EntryId, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record PatientRequeued(Guid SessionId, Guid EntryId, DateTimeOffset OccurredAt) : ISessionEvent;

/// <summary>The session will not happen; <paramref name="EntryIds"/> are the serials it cancelled (their holders are told).</summary>
public sealed record SessionCancelled(Guid SessionId, IReadOnlyList<Guid> EntryIds, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record PatientCheckedIn(Guid SessionId, Guid EntryId, DateTimeOffset OccurredAt) : ISessionEvent;

public sealed record CheckInPolicyChanged(Guid SessionId, bool RequiresCheckIn, DateTimeOffset OccurredAt) : ISessionEvent;
