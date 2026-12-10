using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Chambers;

/// <summary>A doctor-at-chamber pair the signed-in staff member may run sessions for.</summary>
public sealed record ChamberAssignment(Guid DoctorId, string DoctorName, Guid ChamberId, string ChamberName);

public sealed record GetChamberAssignments : IQuery<IReadOnlyList<ChamberAssignment>>;

public sealed class GetChamberAssignmentsHandler(IAppDbContext db, ICurrentUser user)
    : IQueryHandler<GetChamberAssignments, IReadOnlyList<ChamberAssignment>>
{
    public async Task<Result<IReadOnlyList<ChamberAssignment>>> HandleAsync(GetChamberAssignments query, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var rows = await db.ChamberStaff.AsNoTracking()
            .Where(cs => cs.UserId == userId)
            .Join(db.Doctors, cs => cs.DoctorId, d => d.Id, (cs, d) => new { cs, d })
            .Join(db.Chambers, x => x.cs.ChamberId, c => c.Id,
                (x, c) => new ChamberAssignment(x.d.Id, x.d.FullName, c.Id, c.Name))
            .Distinct()
            .ToListAsync(ct);
        return rows;
    }
}

public sealed record ChamberSessionSummary(Guid SessionId, string DoctorName, string ChamberName, DateTimeOffset ScheduledStart,
    DateTimeOffset ScheduledEnd, string Status, int Booked, int MaxPatients, int? NowServing);

public sealed record ListChamberSessions : IQuery<IReadOnlyList<ChamberSessionSummary>>;

public sealed class ListChamberSessionsHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<ListChamberSessions, IReadOnlyList<ChamberSessionSummary>>
{
    public async Task<Result<IReadOnlyList<ChamberSessionSummary>>> HandleAsync(ListChamberSessions query, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var since = clock.GetUtcNow().AddHours(-12);
        var links = db.ChamberStaff.Where(cs => cs.UserId == userId);

        var sessions = await db.Sessions.AsNoTracking()
            .Where(s => links.Any(l => l.DoctorId == s.DoctorId && l.ChamberId == s.ChamberId))
            .Where(s => s.ScheduledEnd >= since || s.Status == SessionStatus.InProgress || s.Status == SessionStatus.Paused)
            .OrderBy(s => s.ScheduledStart)
            .Select(s => new ChamberSessionSummary(
                s.Id,
                db.Doctors.Where(d => d.Id == s.DoctorId).Select(d => d.FullName).Single(),
                db.Chambers.Where(c => c.Id == s.ChamberId).Select(c => c.Name).Single(),
                s.ScheduledStart,
                s.ScheduledEnd,
                s.Status.ToString(),
                s.Entries.Count(e => e.Status != EntryStatus.Cancelled),
                s.MaxPatients,
                s.Entries.Where(e => e.Status == EntryStatus.Called).Select(e => (int?)e.TokenNo).FirstOrDefault()))
            .ToListAsync(ct);
        return sessions;
    }
}
