using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Eta;
using ChamberQ.Domain.Queue;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Queue;

/// <summary>What every watcher of a session receives. Serial numbers and times only: no names, no ids.</summary>
public sealed record PublicQueueView(
    Guid SessionId,
    long QueueVersion,
    string Status,
    int? NowServing,
    int PaceSeconds,
    DateTimeOffset? ResumeExpectedAt,
    bool RequiresCheckIn,
    IReadOnlyList<WaitingSlot> Waiting,
    DateTimeOffset ComputedAt);

/// <summary>Arrived says only that this serial number has checked in; it carries no identity.</summary>
public sealed record WaitingSlot(int TokenNo, int Ahead, DateTimeOffset Eta, bool Arrived);

public sealed record StaffQueueView(
    Guid SessionId,
    long QueueVersion,
    string Status,
    string DoctorName,
    string ChamberName,
    DateTimeOffset ScheduledStart,
    DateTimeOffset ScheduledEnd,
    int PaceSeconds,
    int MaxPatients,
    DateTimeOffset? ResumeExpectedAt,
    bool RequiresCheckIn,
    StaffEntry? Current,
    IReadOnlyList<StaffEntry> Waiting,
    IReadOnlyList<StaffEntry> Skipped,
    IReadOnlyList<StaffEntry> Done);

public sealed record StaffEntry(Guid Id, int TokenNo, string PatientName, string Status, string Source,
    DateTimeOffset? Eta, DateTimeOffset? CalledAt, DateTimeOffset? CompletedAt);

/// <summary>Builds both views from the aggregate, so REST, hub and ticker always agree.</summary>
public sealed class QueueViewService(IAppDbContext db, IQueueEtaCalculator eta, TimeProvider clock)
{
    public async Task<PublicQueueView?> GetPublicAsync(Guid sessionId, CancellationToken ct)
    {
        var session = await LoadAsync(sessionId, ct);
        return session is null ? null : BuildPublic(session);
    }

    public PublicQueueView BuildPublic(ConsultationSession session)
    {
        var slots = eta.Calculate(session).Select(e => new WaitingSlot(e.TokenNo, e.Ahead, e.Eta, e.Arrived)).ToList();
        return new PublicQueueView(session.Id, session.QueueVersion, session.Status.ToString(), session.Current?.TokenNo,
            session.PaceSeconds, session.ResumeExpectedAt, session.RequiresCheckIn, slots, clock.GetUtcNow());
    }

    public async Task<StaffQueueView?> GetStaffAsync(Guid sessionId, CancellationToken ct)
    {
        var session = await LoadAsync(sessionId, ct);
        if (session is null)
        {
            return null;
        }

        var names = await db.Patients.AsNoTracking()
            .Where(p => session.Entries.Select(e => e.PatientId).Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.FullName, ct);
        var header = await db.Doctors.AsNoTracking().Where(d => d.Id == session.DoctorId)
            .Select(d => new
            {
                Doctor = d.FullName,
                Chamber = db.Chambers.Where(c => c.Id == session.ChamberId).Select(c => c.Name).Single(),
            })
            .SingleAsync(ct);
        var etas = eta.Calculate(session).ToDictionary(e => e.EntryId, e => e.Eta);

        StaffEntry Map(QueueEntry e) => new(e.Id, e.TokenNo, names.GetValueOrDefault(e.PatientId, "Unknown"),
            e.Status.ToString(), e.Source.ToString(), etas.TryGetValue(e.Id, out var at) ? at : null, e.CalledAt, e.CompletedAt);

        return new StaffQueueView(session.Id, session.QueueVersion, session.Status.ToString(), header.Doctor, header.Chamber,
            session.ScheduledStart, session.ScheduledEnd, session.PaceSeconds, session.MaxPatients, session.ResumeExpectedAt,
            session.RequiresCheckIn,
            session.Current is { } current ? Map(current) : null,
            session.CallOrder.Select(Map).ToList(),
            session.Entries.Where(e => e.Status == EntryStatus.Skipped).OrderBy(e => e.TokenNo).Select(Map).ToList(),
            session.Entries.Where(e => e.Status is EntryStatus.Completed or EntryStatus.NoShow or EntryStatus.Cancelled)
                .OrderByDescending(e => e.CompletedAt ?? e.BookedAt).Select(Map).ToList());
    }

    private Task<ConsultationSession?> LoadAsync(Guid sessionId, CancellationToken ct) =>
        db.Sessions.AsNoTracking().Include(s => s.Entries).SingleOrDefaultAsync(s => s.Id == sessionId, ct);
}
