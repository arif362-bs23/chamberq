using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Queue;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Security;

/// <summary>
/// Resource-based authorization for sessions, used by every handler and by the hub.
/// Callers turn a "no" into 404 so session ids cannot be probed.
/// </summary>
public sealed class SessionAccess(IAppDbContext db)
{
    /// <summary>The doctor of the session, or staff linked to that doctor at that chamber.</summary>
    public async Task<bool> CanOperateAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var session = await db.Sessions.AsNoTracking()
            .Where(s => s.Id == sessionId)
            .Select(s => new { s.DoctorId, s.ChamberId })
            .SingleOrDefaultAsync(ct);

        if (session is null)
        {
            return false;
        }

        return await db.Doctors.AnyAsync(d => d.Id == session.DoctorId && d.UserId == userId, ct)
            || await db.ChamberStaff.AnyAsync(cs => cs.UserId == userId
                && cs.DoctorId == session.DoctorId && cs.ChamberId == session.ChamberId, ct);
    }

    /// <summary>Operators, plus patients who hold (or held today) a serial in the session.</summary>
    public async Task<bool> CanWatchAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var holdsSerial = await db.QueueEntries.AsNoTracking()
            .Where(e => e.SessionId == sessionId && e.Status != EntryStatus.Cancelled)
            .Join(db.Patients, e => e.PatientId, p => p.Id, (e, p) => p.OwnerUserId)
            .AnyAsync(owner => owner == userId, ct);

        return holdsSerial || await CanOperateAsync(userId, sessionId, ct);
    }
}
