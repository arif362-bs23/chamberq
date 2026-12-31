using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Queue;

/// <summary>
/// One doctor's sitting at one chamber. This aggregate owns its queue and enforces every rule,
/// so the doctor console, the assistant console and background jobs cannot diverge.
/// </summary>
public sealed class ConsultationSession : AggregateRoot, ITenantOwned
{
    private readonly List<QueueEntry> _entries = [];

    private ConsultationSession() { }

    public Guid TenantId { get; private set; }
    public Guid DoctorId { get; private set; }
    public Guid ChamberId { get; private set; }
    public Guid? ScheduleId { get; private set; }
    public DateTimeOffset ScheduledStart { get; private set; }
    public DateTimeOffset ScheduledEnd { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public SessionStatus Status { get; private set; }
    public int MaxPatients { get; private set; }
    public int NextTokenNo { get; private set; }
    public int PaceSeconds { get; private set; }
    public DateTimeOffset? ResumeExpectedAt { get; private set; }

    /// <summary>When true, only patients who have checked in at the chamber can be called.</summary>
    public bool RequiresCheckIn { get; private set; }

    /// <summary>Increases on every change. Clients ignore broadcasts older than what they show.</summary>
    public long QueueVersion { get; private set; }

    public IReadOnlyList<QueueEntry> Entries => _entries;

    public TimeSpan Pace => TimeSpan.FromSeconds(PaceSeconds);

    public QueueEntry? Current => _entries.SingleOrDefault(e => e.Status == EntryStatus.Called);

    /// <summary>Waiting patients in serial (position) order.</summary>
    public IEnumerable<QueueEntry> Waiting => _entries.Where(e => e.IsWaiting).OrderBy(e => e.Position);

    /// <summary>
    /// The order patients will be called in. With check-in required, everyone who has arrived comes
    /// first (in serial order), then those still on their way. Call next, expected times and the staff
    /// list all use this, so they can never disagree.
    /// </summary>
    public IEnumerable<QueueEntry> CallOrder => RequiresCheckIn
        ? Waiting.Where(e => e.Status == EntryStatus.CheckedIn).Concat(Waiting.Where(e => e.Status == EntryStatus.Booked))
        : Waiting;

    private QueueEntry? NextToCall => CallOrder.FirstOrDefault(e => !RequiresCheckIn || e.Status == EntryStatus.CheckedIn);

    public static Result<ConsultationSession> Open(Guid tenantId, Guid doctorId, Guid chamberId,
        DateTimeOffset scheduledStart, DateTimeOffset scheduledEnd, int maxPatients, TimeSpan initialPace, bool requiresCheckIn = false,
        Guid? scheduleId = null)
    {
        if (scheduledEnd <= scheduledStart || maxPatients <= 0 || initialPace <= TimeSpan.Zero)
        {
            return QueueErrors.InvalidSchedule;
        }

        return new ConsultationSession
        {
            TenantId = tenantId,
            DoctorId = doctorId,
            ChamberId = chamberId,
            ScheduledStart = scheduledStart,
            ScheduledEnd = scheduledEnd,
            MaxPatients = maxPatients,
            NextTokenNo = 1,
            PaceSeconds = (int)initialPace.TotalSeconds,
            Status = SessionStatus.Open,
            RequiresCheckIn = requiresCheckIn,
            ScheduleId = scheduleId,
        };
    }

    /// <summary>How many times one patient may cancel and book again in the same session from the app.</summary>
    public const int MaxRebookingsPerPatient = 3;

    public Result<QueueEntry> TakeSerial(Guid patientId, EntrySource source, Guid bookedByUserId, DateTimeOffset now)
    {
        if (Status is not (SessionStatus.Open or SessionStatus.InProgress or SessionStatus.Paused))
        {
            return QueueErrors.BookingClosed;
        }

        if (_entries.Any(e => e.PatientId == patientId && e.HoldsSerial))
        {
            return QueueErrors.AlreadyHasSerial;
        }

        // A patient who keeps booking and cancelling must not be able to churn a session; staff can still add them.
        if (source == EntrySource.App
            && _entries.Count(e => e.PatientId == patientId && e.Status == EntryStatus.Cancelled) >= MaxRebookingsPerPatient)
        {
            return QueueErrors.TooManyCancellations;
        }

        // Capacity counts serials actually held. Cancelled ones free their place, so booking and cancelling in a loop
        // can't make a session look full. Serial numbers still only go up (a cancelled number is never reused).
        if (_entries.Count(e => e.HoldsSerial) >= MaxPatients)
        {
            return QueueErrors.SessionFull;
        }

        var position = _entries.Count == 0 ? 1m : _entries.Max(e => e.Position) + 1m;
        var entry = new QueueEntry(TenantId, Id, patientId, NextTokenNo, position, source, bookedByUserId, now);
        if (source == EntrySource.WalkIn)
        {
            entry.CheckIn(now); // a walk-in is standing at the desk
        }

        NextTokenNo++;
        _entries.Add(entry);
        Changed(new SerialTaken(Id, entry.Id, patientId, entry.TokenNo, now));
        return entry;
    }

    public Result Start(DateTimeOffset now)
    {
        if (Status is not (SessionStatus.Scheduled or SessionStatus.Open))
        {
            return QueueErrors.InvalidTransition;
        }

        Status = SessionStatus.InProgress;
        StartedAt = now;
        Changed(new SessionStarted(Id, now));
        return Result.Success();
    }

    public Result Pause(DateTimeOffset? resumeExpectedAt, DateTimeOffset now)
    {
        if (Status != SessionStatus.InProgress)
        {
            return QueueErrors.SessionNotInProgress;
        }

        if (Current is not null)
        {
            return QueueErrors.ConsultationRunning;
        }

        Status = SessionStatus.Paused;
        ResumeExpectedAt = resumeExpectedAt;
        Changed(new SessionPaused(Id, resumeExpectedAt, now));
        return Result.Success();
    }

    public Result Resume(DateTimeOffset now)
    {
        if (Status != SessionStatus.Paused)
        {
            return QueueErrors.InvalidTransition;
        }

        Status = SessionStatus.InProgress;
        ResumeExpectedAt = null;
        Changed(new SessionResumed(Id, now));
        return Result.Success();
    }

    /// <summary>
    /// One tap: ends the current consultation (if any) and calls the next waiting patient.
    /// <paramref name="expectedCurrentId"/> is what the caller's screen showed as "in consultation";
    /// if someone else has moved the queue since, the call is rejected instead of ending a
    /// patient the doctor has not seen.
    /// </summary>
    public Result<CallNextOutcome> CallNext(Guid? expectedCurrentId, DateTimeOffset now, PacePolicy pace)
    {
        if (Status != SessionStatus.InProgress)
        {
            return QueueErrors.SessionNotInProgress;
        }

        var current = Current;
        if (current?.Id != expectedCurrentId)
        {
            return QueueErrors.StaleView;
        }

        var next = NextToCall;
        if (current is null && next is null)
        {
            return Waiting.Any() ? QueueErrors.NobodyArrived : QueueErrors.QueueEmpty;
        }

        if (current is not null)
        {
            Complete(current, now, pace);
        }

        if (next is not null)
        {
            next.MarkCalled(now);
            Changed(new PatientCalled(Id, next.Id, next.PatientId, next.TokenNo, now));
        }

        return new CallNextOutcome(current?.Id, next?.Id);
    }

    /// <summary>Ends the current consultation without calling anyone (last patient, or before a break).</summary>
    public Result EndCurrent(Guid expectedCurrentId, DateTimeOffset now, PacePolicy pace)
    {
        var current = Current;
        if (current is null || current.Id != expectedCurrentId)
        {
            return QueueErrors.StaleView;
        }

        Complete(current, now, pace);
        return Result.Success();
    }

    /// <summary>The called patient is not present. They keep their serial and can be recalled.</summary>
    public Result Skip(Guid entryId, DateTimeOffset now)
    {
        var entry = Find(entryId);
        if (entry is null)
        {
            return QueueErrors.SerialNotFound;
        }

        if (entry.Status != EntryStatus.Called)
        {
            return QueueErrors.InvalidTransition;
        }

        entry.Skip();
        Changed(new PatientSkipped(Id, entry.Id, now));
        return Result.Success();
    }

    /// <summary>A skipped patient has arrived: put them first in line.</summary>
    public Result Recall(Guid entryId, DateTimeOffset now)
    {
        var entry = Find(entryId);
        if (entry is null)
        {
            return QueueErrors.SerialNotFound;
        }

        if (entry.Status != EntryStatus.Skipped)
        {
            return QueueErrors.InvalidTransition;
        }

        var front = Waiting.Select(e => e.Position).DefaultIfEmpty(1m).Min();
        entry.Requeue(front - 1m, now);
        Changed(new PatientRequeued(Id, entry.Id, now));
        return Result.Success();
    }

    public Result CheckIn(Guid entryId, DateTimeOffset now)
    {
        var entry = Find(entryId);
        if (entry is null)
        {
            return QueueErrors.SerialNotFound;
        }

        if (entry.Status != EntryStatus.Booked)
        {
            return QueueErrors.InvalidTransition;
        }

        entry.CheckIn(now);
        Changed(new PatientCheckedIn(Id, entry.Id, now));
        return Result.Success();
    }

    /// <summary>Turns "call only patients who have arrived" on or off for this session.</summary>
    public Result SetCheckInRequired(bool required, DateTimeOffset now)
    {
        if (Status is SessionStatus.Closed or SessionStatus.Cancelled)
        {
            return QueueErrors.InvalidTransition;
        }

        if (RequiresCheckIn != required)
        {
            RequiresCheckIn = required;
            Changed(new CheckInPolicyChanged(Id, required, now));
        }

        return Result.Success();
    }

    public Result CancelSerial(Guid entryId, DateTimeOffset now)
    {
        var entry = Find(entryId);
        if (entry is null)
        {
            return QueueErrors.SerialNotFound;
        }

        if (!entry.IsWaiting)
        {
            return QueueErrors.InvalidTransition;
        }

        entry.Cancel();
        Changed(new SerialCancelled(Id, entry.Id, now));
        return Result.Success();
    }

    /// <summary>The doctor won't come: every serial is cancelled (not a no-show: it isn't the patient's fault).</summary>
    public Result Cancel(DateTimeOffset now)
    {
        if (Status is not (SessionStatus.Scheduled or SessionStatus.Open))
        {
            return QueueErrors.InvalidTransition;
        }

        var affected = _entries.Where(e => e.HoldsSerial).ToList();
        affected.ForEach(e => e.Cancel());
        Status = SessionStatus.Cancelled;
        ClosedAt = now;
        Changed(new SessionCancelled(Id, affected.Select(e => e.Id).ToList(), now));
        return Result.Success();
    }

    /// <summary>
    /// When the session looks forgotten: past its scheduled end by <paramref name="grace"/> and nothing
    /// has happened in the queue for that long. A running consultation is never interrupted.
    /// </summary>
    public bool IsForgotten(DateTimeOffset now, TimeSpan grace)
    {
        if (now < ScheduledEnd + grace)
        {
            return false;
        }

        var lastAction = new[] { StartedAt, ResumeExpectedAt }
            .Concat(_entries.SelectMany(e => new[] { e.CalledAt, e.CompletedAt, e.CheckedInAt }))
            .Where(t => t is not null && t <= now)
            .Select(t => t!.Value)
            .DefaultIfEmpty(ScheduledStart)
            .Max();
        return now - lastAction >= grace;
    }

    /// <summary>Closes the session: completes the current consultation and marks everyone left as a no-show.</summary>
    public Result Close(DateTimeOffset now, PacePolicy pace)
    {
        if (Status is SessionStatus.Closed or SessionStatus.Cancelled)
        {
            return QueueErrors.InvalidTransition;
        }

        if (Current is { } current)
        {
            Complete(current, now, pace);
        }

        foreach (var entry in _entries.Where(e => e.IsWaiting || e.Status == EntryStatus.Skipped))
        {
            entry.MarkNoShow();
        }

        Status = SessionStatus.Closed;
        ClosedAt = now;
        Changed(new SessionClosed(Id, now));
        return Result.Success();
    }

    private QueueEntry? Find(Guid entryId) => _entries.SingleOrDefault(e => e.Id == entryId);

    private void Complete(QueueEntry entry, DateTimeOffset now, PacePolicy pace)
    {
        var actual = entry.Complete(now);
        PaceSeconds = (int)pace.Learn(Pace, actual).TotalSeconds;
        Changed(new ConsultationEnded(Id, entry.Id, entry.PatientId, entry.TokenNo, now));
    }

    private void Changed(IDomainEvent domainEvent)
    {
        QueueVersion++;
        Raise(domainEvent);
    }
}

public sealed record CallNextOutcome(Guid? EndedEntryId, Guid? CalledEntryId);
