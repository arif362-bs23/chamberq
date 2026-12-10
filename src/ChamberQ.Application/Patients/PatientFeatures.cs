using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Eta;
using ChamberQ.Application.Queue;
using ChamberQ.Application.Security;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Patients;

internal static class PatientErrors
{
    public static readonly Error ProfileMissing = Error.Validation("patient.profile_missing", "Add your name before taking a serial.");
    public static readonly Error PatientNotFound = Error.NotFound("patient.not_found", "That patient profile does not exist.");
}

// ---------- Profile ----------

public sealed record SaveProfile(string FullName) : ICommand<Done>;

public sealed class SaveProfileValidator : AbstractValidator<SaveProfile>
{
    public SaveProfileValidator() => RuleFor(x => x.FullName).NotEmpty().Length(2, 100);
}

public sealed class SaveProfileHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<SaveProfile, Done>
{
    public async Task<Result<Done>> HandleAsync(SaveProfile command, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var self = await db.Patients.SingleOrDefaultAsync(p => p.OwnerUserId == userId && p.Relation == "self", ct);
        if (self is null)
        {
            db.Patients.Add(new Patient(userId, command.FullName.Trim(), "self", clock.GetUtcNow()));
        }
        else
        {
            self.Rename(command.FullName.Trim());
        }

        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}

// ---------- Browse sessions ----------

public sealed record OpenSessionSummary(Guid SessionId, string DoctorName, string Specialty, string ChamberName, string ChamberAddress,
    DateTimeOffset ScheduledStart, DateTimeOffset ScheduledEnd, string Status, int Booked, int MaxPatients, int? NowServing);

public sealed record ListBookableSessions : IQuery<IReadOnlyList<OpenSessionSummary>>;

public sealed class ListBookableSessionsHandler(IAppDbContext db, TimeProvider clock)
    : IQueryHandler<ListBookableSessions, IReadOnlyList<OpenSessionSummary>>
{
    public async Task<Result<IReadOnlyList<OpenSessionSummary>>> HandleAsync(ListBookableSessions query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var sessions = await db.Sessions.AsNoTracking()
            .Where(s => (s.Status == SessionStatus.Open || s.Status == SessionStatus.InProgress || s.Status == SessionStatus.Paused)
                && s.ScheduledEnd > now)
            .OrderBy(s => s.ScheduledStart)
            .Take(50)
            .Select(s => new OpenSessionSummary(
                s.Id,
                db.Doctors.Where(d => d.Id == s.DoctorId).Select(d => d.FullName).Single(),
                db.Doctors.Where(d => d.Id == s.DoctorId).Select(d => d.Specialty).Single(),
                db.Chambers.Where(c => c.Id == s.ChamberId).Select(c => c.Name).Single(),
                db.Chambers.Where(c => c.Id == s.ChamberId).Select(c => c.Address).Single(),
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

// ---------- Take / cancel a serial ----------

public sealed record TakeSerial(Guid SessionId, Guid? PatientId) : ICommand<TakenSerial>;

public sealed record TakenSerial(Guid SerialId, int TokenNo);

public sealed class TakeSerialHandler(IAppDbContext db, ICurrentUser user, ISessionWorkspace workspace, TimeProvider clock,
    Billing.Entitlements entitlements)
    : ICommandHandler<TakeSerial, TakenSerial>
{
    public async Task<Result<TakenSerial>> HandleAsync(TakeSerial command, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var patientId = await db.Patients
            .Where(p => p.OwnerUserId == userId && (command.PatientId == null ? p.Relation == "self" : p.Id == command.PatientId))
            .Select(p => (Guid?)p.Id)
            .SingleOrDefaultAsync(ct);
        if (patientId is null)
        {
            return command.PatientId is null ? PatientErrors.ProfileMissing : PatientErrors.PatientNotFound;
        }

        var tenantId = await db.Sessions.Where(s => s.Id == command.SessionId).Select(s => (Guid?)s.TenantId).SingleOrDefaultAsync(ct);
        if (tenantId is null)
        {
            return QueueErrors.SessionNotFound;
        }

        var inService = await entitlements.EnsureInServiceAsync(tenantId.Value, ct);
        if (!inService.IsSuccess)
        {
            return Error.Conflict("serial.unavailable", "This chamber isn't taking serials through ChamberQ at the moment.");
        }

        return await workspace.ExecuteAsync<TakenSerial>(command.SessionId, s =>
        {
            var taken = s.TakeSerial(patientId.Value, EntrySource.App, userId, clock.GetUtcNow());
            return Task.FromResult<Result<TakenSerial>>(taken.IsSuccess
                ? new TakenSerial(taken.Value.Id, taken.Value.TokenNo)
                : taken.Error!);
        }, ct);
    }
}

public sealed record CancelMySerial(Guid SerialId) : ICommand<Done>;

public sealed class CancelMySerialHandler(IAppDbContext db, ICurrentUser user, ISessionWorkspace workspace, TimeProvider clock)
    : ICommandHandler<CancelMySerial, Done>
{
    public async Task<Result<Done>> HandleAsync(CancelMySerial command, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var sessionId = await db.QueueEntries
            .Where(e => e.Id == command.SerialId)
            .Join(db.Patients, e => e.PatientId, p => p.Id, (e, p) => new { e.SessionId, p.OwnerUserId })
            .Where(x => x.OwnerUserId == userId)
            .Select(x => (Guid?)x.SessionId)
            .SingleOrDefaultAsync(ct);
        if (sessionId is null)
        {
            return QueueErrors.SerialNotFound;
        }

        return await workspace.ExecuteAsync<Done>(sessionId.Value, s =>
        {
            var cancelled = s.CancelSerial(command.SerialId, clock.GetUtcNow());
            return Task.FromResult<Result<Done>>(cancelled.IsSuccess ? Done.Value : cancelled.Error!);
        }, ct);
    }
}

// ---------- My serials with live expected times ----------

public sealed record MySerial(Guid SerialId, Guid SessionId, Guid PatientId, int TokenNo, string Status, string PatientName,
    string DoctorName, string ChamberName, DateTimeOffset ScheduledStart, string SessionStatus,
    int? NowServing, int? Ahead, DateTimeOffset? Eta, bool RequiresCheckIn, string ChamberAddress, double? ChamberLatitude, double? ChamberLongitude);

public sealed record GetMySerials : IQuery<IReadOnlyList<MySerial>>;

public sealed class GetMySerialsHandler(IAppDbContext db, ICurrentUser user, IQueueEtaCalculator eta, TimeProvider clock)
    : IQueryHandler<GetMySerials, IReadOnlyList<MySerial>>
{
    public async Task<Result<IReadOnlyList<MySerial>>> HandleAsync(GetMySerials query, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var since = clock.GetUtcNow().AddHours(-12);
        var patients = await db.Patients.AsNoTracking().Where(p => p.OwnerUserId == userId)
            .ToDictionaryAsync(p => p.Id, p => p.FullName, ct);
        var patientIds = patients.Keys.ToList();

        var sessions = await db.Sessions.AsNoTracking()
            .Include(s => s.Entries)
            .Where(s => s.ScheduledEnd >= since && s.Entries.Any(e => patientIds.Contains(e.PatientId)))
            .OrderBy(s => s.ScheduledStart)
            .ToListAsync(ct);

        var headers = await db.Doctors.AsNoTracking()
            .Where(d => sessions.Select(s => s.DoctorId).Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.FullName, ct);
        var chambers = await db.Chambers.AsNoTracking()
            .Where(c => sessions.Select(s => s.ChamberId).Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var result = new List<MySerial>();
        foreach (var session in sessions)
        {
            var etas = eta.Calculate(session).ToDictionary(e => e.EntryId);
            foreach (var entry in session.Entries.Where(e => patients.ContainsKey(e.PatientId) && e.Status != EntryStatus.Cancelled))
            {
                etas.TryGetValue(entry.Id, out var mine);
                result.Add(new MySerial(entry.Id, session.Id, entry.PatientId, entry.TokenNo, entry.Status.ToString(), patients[entry.PatientId],
                    headers[session.DoctorId], chambers[session.ChamberId].Name, session.ScheduledStart, session.Status.ToString(),
                    session.Current?.TokenNo, mine?.Ahead, mine?.Eta, session.RequiresCheckIn,
                    chambers[session.ChamberId].Address, chambers[session.ChamberId].Latitude, chambers[session.ChamberId].Longitude));
            }
        }

        return result;
    }
}

// ---------- Public queue (what any participant may see) ----------

public sealed record GetPublicQueue(Guid SessionId) : IQuery<PublicQueueView>;

public sealed class GetPublicQueueHandler(SessionAccess access, ICurrentUser user, QueueViewService views)
    : IQueryHandler<GetPublicQueue, PublicQueueView>
{
    public async Task<Result<PublicQueueView>> HandleAsync(GetPublicQueue query, CancellationToken ct)
    {
        if (!await access.CanWatchAsync(user.RequiredUserId, query.SessionId, ct))
        {
            return QueueErrors.SessionNotFound;
        }

        var view = await views.GetPublicAsync(query.SessionId, ct);
        return view is null ? QueueErrors.SessionNotFound : view;
    }
}
