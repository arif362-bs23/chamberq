using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Admin;

// Reports aggregate in memory over a projection of the period's serials. That is fast for a chamber
// network (tens of thousands of rows a year); at larger scale move these to SQL aggregates on the
// read replica (architecture §10) without changing the shapes below.

internal sealed record EntryRow(Guid SessionId, Guid DoctorId, Guid ChamberId, DateTimeOffset ScheduledStart, DateTimeOffset? StartedAt,
    Guid EntryId, Guid PatientId, EntryStatus Status, EntrySource Source, DateTimeOffset BookedAt, DateTimeOffset? CheckedInAt,
    DateTimeOffset? CalledAt, DateTimeOffset? CompletedAt);

internal sealed record SessionRow(Guid Id, Guid DoctorId, Guid ChamberId, DateTimeOffset ScheduledStart, DateTimeOffset ScheduledEnd,
    DateTimeOffset? StartedAt, DateTimeOffset? ClosedAt, SessionStatus Status, int MaxPatients);

/// <summary>Shared loading for every report: same filter, same tenant scope, same names.</summary>
public sealed class ReportData(IAppDbContext db, TenantCalendar calendar)
{
    internal async Task<(TimeZoneInfo Zone, List<SessionRow> Sessions, List<EntryRow> Entries)> LoadAsync(ReportFilter f, CancellationToken ct)
    {
        var zone = await calendar.ZoneAsync(ct);
        var (start, end) = TenantCalendar.UtcRange(f.From, f.To, zone);

        var sessions = await db.Sessions.AsNoTracking()
            .Where(s => s.ScheduledStart >= start && s.ScheduledStart < end)
            .Where(s => f.DoctorId == null || s.DoctorId == f.DoctorId)
            .Where(s => f.ChamberId == null || s.ChamberId == f.ChamberId)
            .Select(s => new SessionRow(s.Id, s.DoctorId, s.ChamberId, s.ScheduledStart, s.ScheduledEnd, s.StartedAt, s.ClosedAt, s.Status, s.MaxPatients))
            .ToListAsync(ct);
        var ids = sessions.Select(s => s.Id).ToList();

        var entries = await db.QueueEntries.AsNoTracking()
            .Where(e => ids.Contains(e.SessionId))
            .Join(db.Sessions, e => e.SessionId, s => s.Id, (e, s) => new EntryRow(s.Id, s.DoctorId, s.ChamberId, s.ScheduledStart, s.StartedAt,
                e.Id, e.PatientId, e.Status, e.Source, e.BookedAt, e.CheckedInAt, e.CalledAt, e.CompletedAt))
            .ToListAsync(ct);
        return (zone, sessions, entries);
    }

    public async Task<Dictionary<Guid, (string Name, string Specialty)>> DoctorsAsync(CancellationToken ct)
    {
        var linked = db.ChamberStaff.Select(s => s.DoctorId); // tenant-filtered
        return await db.Doctors.AsNoTracking().Where(d => linked.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => (d.FullName, d.Specialty), ct);
    }

    public Task<Dictionary<Guid, string>> ChambersAsync(CancellationToken ct) =>
        db.Chambers.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);

    public Task<Dictionary<Guid, string>> PatientNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return db.Patients.AsNoTracking().Where(p => list.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.FullName, ct);
    }
}

// ======================= Analytics =======================

public sealed record Distribution(double? Average, double? Median, double? P90);

public sealed record DayPoint(DateOnly Day, int Serials, int Seen, int NoShows);

public sealed record HourPoint(int Hour, int Called);

public sealed record DoctorPerformance(Guid DoctorId, string Name, string Specialty, int Sessions, int Serials, int Seen, int NoShows,
    double? NoShowRate, double? AverageConsultMinutes, double? AverageWaitMinutes, double? AverageStartDelayMinutes);

public sealed record ChamberPerformance(Guid ChamberId, string Name, int Sessions, int Serials, int Seen, int NoShows,
    double? NoShowRate, double? AverageWaitMinutes, double? Utilisation);

public sealed record AnalyticsReport(
    DateOnly From,
    DateOnly To,
    int Sessions,
    int Serials,
    int Seen,
    int NoShows,
    int Cancelled,
    double? NoShowRate,
    int BookedInApp,
    int WalkIns,
    int PhoneBookings,
    int UniquePatients,
    int NewPatients,
    int ReturningPatients,
    Distribution WaitMinutes,
    Distribution ConsultMinutes,
    double? AverageStartDelayMinutes,
    IReadOnlyList<DayPoint> Daily,
    IReadOnlyList<HourPoint> PeakHours,
    IReadOnlyList<DoctorPerformance> Doctors,
    IReadOnlyList<ChamberPerformance> Chambers);

public sealed record GetAnalytics(ReportFilter Filter) : IQuery<AnalyticsReport>;

public sealed class GetAnalyticsHandler(IAppDbContext db, ICurrentUser user, ReportData data) : IQueryHandler<GetAnalytics, AnalyticsReport>
{
    public async Task<Result<AnalyticsReport>> HandleAsync(GetAnalytics query, CancellationToken ct)
    {
        if (!AdminErrors.Tenant(user).IsSuccess)
        {
            return AdminErrors.NoOrganization;
        }

        var f = query.Filter;
        if (f.Problem() is { } problem)
        {
            return problem;
        }

        var (zone, sessions, entries) = await data.LoadAsync(f, ct);
        var doctors = await data.DoctorsAsync(ct);
        var chambers = await data.ChambersAsync(ct);
        var live = entries.Where(e => e.Status != EntryStatus.Cancelled).ToList();

        static double? Delay(SessionRow s) => s.StartedAt is { } at ? Math.Round((at - s.ScheduledStart).TotalMinutes, 1) : null;
        List<double> Waits(IEnumerable<EntryRow> rows) =>
            rows.Select(e => ReportMath.WaitMinutes(e.BookedAt, e.StartedAt, e.CalledAt)).OfType<double>().ToList();
        static List<double> Consults(IEnumerable<EntryRow> rows) =>
            rows.Where(e => e is { Status: EntryStatus.Completed, CalledAt: not null, CompletedAt: not null })
                .Select(e => (e.CompletedAt!.Value - e.CalledAt!.Value).TotalMinutes).ToList();

        var waits = Waits(live);
        var consults = Consults(live);
        var delays = sessions.Select(Delay).OfType<double>().ToList();

        // New = first ever serial with this organisation falls inside the period.
        var patientIds = live.Select(e => e.PatientId).Distinct().ToList();
        var firstSeen = await db.QueueEntries.AsNoTracking()
            .Where(e => patientIds.Contains(e.PatientId) && e.Status != EntryStatus.Cancelled)
            .GroupBy(e => e.PatientId)
            .Select(g => new { g.Key, First = g.Min(e => e.BookedAt) })
            .ToDictionaryAsync(x => x.Key, x => x.First, ct);
        var periodStart = TenantCalendar.UtcRange(f.From, f.To, zone).Start;
        var newPatients = firstSeen.Count(p => p.Value >= periodStart);

        var days = Enumerable.Range(0, f.To.DayNumber - f.From.DayNumber + 1).Select(f.From.AddDays).ToList();
        var byDay = live.GroupBy(e => TenantCalendar.LocalDay(e.ScheduledStart, zone)).ToDictionary(g => g.Key, g => g.ToList());
        var daily = days.Select(d => byDay.TryGetValue(d, out var rows)
            ? new DayPoint(d, rows.Count, rows.Count(e => e.Status == EntryStatus.Completed), rows.Count(e => e.Status == EntryStatus.NoShow))
            : new DayPoint(d, 0, 0, 0)).ToList();

        var hours = live.Where(e => e.CalledAt is not null)
            .GroupBy(e => TenantCalendar.Local(e.CalledAt!.Value, zone).Hour)
            .ToDictionary(g => g.Key, g => g.Count());
        var peak = Enumerable.Range(0, 24).Select(h => new HourPoint(h, hours.GetValueOrDefault(h))).ToList();

        var doctorRows = sessions.GroupBy(s => s.DoctorId).Select(g =>
        {
            var rows = live.Where(e => e.DoctorId == g.Key).ToList();
            var seen = rows.Count(e => e.Status == EntryStatus.Completed);
            var noShows = rows.Count(e => e.Status == EntryStatus.NoShow);
            var (name, specialty) = doctors.GetValueOrDefault(g.Key, ("Unknown doctor", ""));
            return new DoctorPerformance(g.Key, name, specialty, g.Count(), rows.Count, seen, noShows, ReportMath.NoShowRate(seen, noShows),
                ReportMath.Average(Consults(rows)), ReportMath.Average(Waits(rows)), ReportMath.Average(g.Select(Delay).OfType<double>().ToList()));
        }).OrderByDescending(d => d.Seen).ThenBy(d => d.Name).ToList();

        var chamberRows = sessions.GroupBy(s => s.ChamberId).Select(g =>
        {
            var rows = live.Where(e => e.ChamberId == g.Key).ToList();
            var seen = rows.Count(e => e.Status == EntryStatus.Completed);
            var noShows = rows.Count(e => e.Status == EntryStatus.NoShow);
            var capacity = g.Sum(s => s.MaxPatients);
            return new ChamberPerformance(g.Key, chambers.GetValueOrDefault(g.Key, "Unknown chamber"), g.Count(), rows.Count, seen, noShows,
                ReportMath.NoShowRate(seen, noShows), ReportMath.Average(Waits(rows)),
                capacity == 0 ? null : Math.Round(100.0 * rows.Count / capacity, 1));
        }).OrderByDescending(c => c.Serials).ToList();

        var seenTotal = live.Count(e => e.Status == EntryStatus.Completed);
        var noShowTotal = live.Count(e => e.Status == EntryStatus.NoShow);
        return new AnalyticsReport(f.From, f.To, sessions.Count, live.Count, seenTotal, noShowTotal,
            entries.Count(e => e.Status == EntryStatus.Cancelled), ReportMath.NoShowRate(seenTotal, noShowTotal),
            live.Count(e => e.Source == EntrySource.App), live.Count(e => e.Source == EntrySource.WalkIn), live.Count(e => e.Source == EntrySource.Phone),
            patientIds.Count, newPatients, patientIds.Count - newPatients,
            new Distribution(ReportMath.Average(waits), ReportMath.Percentile(waits, 50), ReportMath.Percentile(waits, 90)),
            new Distribution(ReportMath.Average(consults), ReportMath.Percentile(consults, 50), ReportMath.Percentile(consults, 90)),
            ReportMath.Average(delays), daily, peak, doctorRows, chamberRows);
    }
}

// ======================= Sessions =======================

public sealed record SessionReportRow(Guid SessionId, DateTimeOffset ScheduledStart, string Doctor, string Chamber, string Status,
    int Serials, int Seen, int NoShows, double? StartDelayMinutes, double? DurationMinutes, double? AverageWaitMinutes);

public sealed record SessionReportPage(int Total, int Page, int PageSize, IReadOnlyList<SessionReportRow> Rows);

public sealed record ListSessionReports(ReportFilter Filter, int Page, int PageSize) : IQuery<SessionReportPage>;

public sealed class ListSessionReportsHandler(ICurrentUser user, ReportData data) : IQueryHandler<ListSessionReports, SessionReportPage>
{
    public async Task<Result<SessionReportPage>> HandleAsync(ListSessionReports query, CancellationToken ct)
    {
        if (!AdminErrors.Tenant(user).IsSuccess)
        {
            return AdminErrors.NoOrganization;
        }

        if (query.Filter.Problem() is { } problem)
        {
            return problem;
        }

        var (_, sessions, entries) = await data.LoadAsync(query.Filter, ct);
        var doctors = await data.DoctorsAsync(ct);
        var chambers = await data.ChambersAsync(ct);
        var bySession = entries.Where(e => e.Status != EntryStatus.Cancelled).ToLookup(e => e.SessionId);
        var size = Math.Clamp(query.PageSize, 1, 5000);

        var rows = sessions.OrderByDescending(s => s.ScheduledStart)
            .Skip(Math.Max(0, query.Page) * size).Take(size)
            .Select(s =>
            {
                var mine = bySession[s.Id].ToList();
                var waits = mine.Select(e => ReportMath.WaitMinutes(e.BookedAt, e.StartedAt, e.CalledAt)).OfType<double>().ToList();
                return new SessionReportRow(s.Id, s.ScheduledStart, doctors.GetValueOrDefault(s.DoctorId).Name ?? "Unknown doctor",
                    chambers.GetValueOrDefault(s.ChamberId, "Unknown chamber"), s.Status.ToString(), mine.Count,
                    mine.Count(e => e.Status == EntryStatus.Completed), mine.Count(e => e.Status == EntryStatus.NoShow),
                    s.StartedAt is { } st ? Math.Round((st - s.ScheduledStart).TotalMinutes, 1) : null,
                    s is { StartedAt: not null, ClosedAt: not null } ? Math.Round((s.ClosedAt!.Value - s.StartedAt!.Value).TotalMinutes, 1) : null,
                    ReportMath.Average(waits));
            }).ToList();
        return new SessionReportPage(sessions.Count, query.Page, size, rows);
    }
}

public sealed record SessionPatientRow(Guid EntryId, int TokenNo, string PatientName, string Source, string Status, DateTimeOffset BookedAt,
    DateTimeOffset? CheckedInAt, DateTimeOffset? CalledAt, DateTimeOffset? CompletedAt, double? WaitMinutes, double? ConsultMinutes);

public sealed record ActivityItem(DateTimeOffset At, string Type, string Actor, int? TokenNo);

public sealed record SessionReportDetail(Guid SessionId, string Doctor, string Chamber, string Status, DateTimeOffset ScheduledStart,
    DateTimeOffset ScheduledEnd, DateTimeOffset? StartedAt, DateTimeOffset? ClosedAt, int PaceSeconds, bool RequiresCheckIn,
    IReadOnlyList<SessionPatientRow> Patients, IReadOnlyList<ActivityItem> Activity);

public sealed record GetSessionReport(Guid SessionId) : IQuery<SessionReportDetail>;

public sealed class GetSessionReportHandler(IAppDbContext db, ICurrentUser user, ReportData data, IStaffAccounts accounts)
    : IQueryHandler<GetSessionReport, SessionReportDetail>
{
    public async Task<Result<SessionReportDetail>> HandleAsync(GetSessionReport query, CancellationToken ct)
    {
        if (!AdminErrors.Tenant(user).IsSuccess)
        {
            return AdminErrors.NoOrganization;
        }

        var s = await db.Sessions.AsNoTracking().Include(x => x.Entries).SingleOrDefaultAsync(x => x.Id == query.SessionId, ct);
        if (s is null)
        {
            return QueueErrors.SessionNotFound; // also when it belongs to another organisation
        }

        var names = await data.PatientNamesAsync(s.Entries.Select(e => e.PatientId), ct);
        var doctor = await db.Doctors.Where(d => d.Id == s.DoctorId).Select(d => d.FullName).SingleAsync(ct);
        var chamber = await db.Chambers.Where(c => c.Id == s.ChamberId).Select(c => c.Name).SingleAsync(ct);

        var patients = s.Entries.OrderBy(e => e.TokenNo).Select(e => new SessionPatientRow(e.Id, e.TokenNo,
            names.GetValueOrDefault(e.PatientId, "Unknown"), e.Source.ToString(), e.Status.ToString(), e.BookedAt, e.CheckedInAt, e.CalledAt,
            e.CompletedAt, ReportMath.WaitMinutes(e.BookedAt, s.StartedAt, e.CalledAt) is { } w ? Math.Round(w, 1) : null,
            e is { CalledAt: not null, CompletedAt: not null } ? Math.Round((e.CompletedAt!.Value - e.CalledAt!.Value).TotalMinutes, 1) : null)).ToList();

        var activity = await db.QueueActivities.AsNoTracking().Where(a => a.SessionId == s.Id)
            .OrderBy(a => a.OccurredAt).ThenBy(a => a.Id).Take(2000).ToListAsync(ct);
        var actors = await accounts.DescribeAsync(activity.Where(a => a.ActorUserId != null).Select(a => a.ActorUserId!.Value).Distinct().ToList(), ct);
        var tokens = s.Entries.ToDictionary(e => e.Id, e => e.TokenNo);

        string Actor(Guid? id) => id is null ? "System"
            : actors.TryGetValue(id.Value, out var who) && (who.FullName ?? who.Email) is { } n ? n
            : "Patient (app)";

        return new SessionReportDetail(s.Id, doctor, chamber, s.Status.ToString(), s.ScheduledStart, s.ScheduledEnd, s.StartedAt, s.ClosedAt,
            s.PaceSeconds, s.RequiresCheckIn, patients,
            activity.Select(a => new ActivityItem(a.OccurredAt, a.Type, Actor(a.ActorUserId),
                a.EntryId is { } eid && tokens.TryGetValue(eid, out var t) ? t : null)).ToList());
    }
}

// ======================= Patients =======================

public sealed record PatientReportRow(Guid PatientId, string Name, string? Phone, string Kind, int Visits, int Seen, int NoShows,
    DateTimeOffset FirstVisit, DateTimeOffset LastVisit);

public sealed record PatientReportPage(int Total, int Page, int PageSize, IReadOnlyList<PatientReportRow> Rows);

public sealed record ListPatientReports(string? Search, int Page, int PageSize) : IQuery<PatientReportPage>;

/// <summary>Only patients who have held a serial with this organisation; phone numbers are masked.</summary>
public sealed class ListPatientReportsHandler(IAppDbContext db, ICurrentUser user, IUserDirectory users)
    : IQueryHandler<ListPatientReports, PatientReportPage>
{
    public async Task<Result<PatientReportPage>> HandleAsync(ListPatientReports query, CancellationToken ct)
    {
        if (!AdminErrors.Tenant(user).IsSuccess)
        {
            return AdminErrors.NoOrganization;
        }

        var entries = db.QueueEntries.AsNoTracking().Where(e => e.Status != EntryStatus.Cancelled); // tenant-filtered
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            if (term.Length > 100)
            {
                return Error.Validation("report.search", "Search with 100 characters or fewer.");
            }

            // Case-insensitive contains; EF escapes the term, so % and _ are matched literally.
            var lowered = term.ToLowerInvariant();
#pragma warning disable CA1862 // runs in SQL: EF translates ToLower/Contains, not the StringComparison overload
            var matching = db.Patients.Where(p => p.FullName.ToLower().Contains(lowered)).Select(p => p.Id);
#pragma warning restore CA1862
            entries = entries.Where(e => matching.Contains(e.PatientId));
        }

        var grouped = entries.GroupBy(e => e.PatientId).Select(g => new
        {
            PatientId = g.Key,
            Visits = g.Count(),
            Seen = g.Count(e => e.Status == EntryStatus.Completed),
            NoShows = g.Count(e => e.Status == EntryStatus.NoShow),
            First = g.Min(e => e.BookedAt),
            Last = g.Max(e => e.BookedAt),
        });

        var size = Math.Clamp(query.PageSize, 1, 5000);
        var total = await grouped.CountAsync(ct);
        var page = await grouped.OrderByDescending(x => x.Last).Skip(Math.Max(0, query.Page) * size).Take(size).ToListAsync(ct);

        var ids = page.Select(p => p.PatientId).ToList();
        var patients = await db.Patients.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var phones = await users.GetPhonesAsync(patients.Values.Where(p => p.OwnerUserId != null).Select(p => p.OwnerUserId!.Value).Distinct().ToList(), ct);

        var rows = page.Select(x =>
        {
            var p = patients.GetValueOrDefault(x.PatientId);
            var phone = p?.OwnerUserId is { } owner ? ReportMath.MaskPhone(phones.GetValueOrDefault(owner)) : null;
            return new PatientReportRow(x.PatientId, p?.FullName ?? "Unknown", phone, p?.OwnerUserId is null ? "Walk-in" : "App",
                x.Visits, x.Seen, x.NoShows, x.First, x.Last);
        }).ToList();
        return new PatientReportPage(total, query.Page, size, rows);
    }
}

public sealed record PatientVisit(Guid SessionId, DateTimeOffset ScheduledStart, string Doctor, string Chamber, int TokenNo, string Status,
    string Source, DateTimeOffset? CalledAt, double? WaitMinutes, double? ConsultMinutes);

public sealed record PatientHistory(Guid PatientId, string Name, string? Phone, string Kind, int Visits, int Seen, int NoShows, double? NoShowRate,
    IReadOnlyList<PatientVisit> VisitList);

public sealed record GetPatientHistory(Guid PatientId) : IQuery<PatientHistory>;

/// <summary>A patient's visits to this organisation. Viewing it is written to the audit log.</summary>
public sealed class GetPatientHistoryHandler(IAppDbContext db, ICurrentUser user, IUserDirectory users, AuditTrail audit)
    : IQueryHandler<GetPatientHistory, PatientHistory>
{
    private static readonly Error NotFound = Error.NotFound("report.patient_not_found", "That patient has no visits with your organisation.");

    public async Task<Result<PatientHistory>> HandleAsync(GetPatientHistory query, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var visits = await db.QueueEntries.AsNoTracking()
            .Where(e => e.PatientId == query.PatientId && e.Status != EntryStatus.Cancelled) // tenant-filtered
            .Join(db.Sessions, e => e.SessionId, s => s.Id, (e, s) => new { e, s })
            .OrderByDescending(x => x.s.ScheduledStart)
            .Take(500)
            .Select(x => new
            {
                x.s.Id,
                x.s.ScheduledStart,
                x.s.StartedAt,
                x.s.DoctorId,
                x.s.ChamberId,
                x.e.TokenNo,
                x.e.Status,
                x.e.Source,
                x.e.BookedAt,
                x.e.CalledAt,
                x.e.CompletedAt,
            })
            .ToListAsync(ct);
        if (visits.Count == 0)
        {
            return NotFound; // never reveal patients of other organisations
        }

        var patient = await db.Patients.AsNoTracking().SingleAsync(p => p.Id == query.PatientId, ct);
        var phone = patient.OwnerUserId is { } owner ? ReportMath.MaskPhone(await users.GetPhoneAsync(owner, ct)) : null;
        var doctorIds = visits.Select(v => v.DoctorId).Distinct().ToList();
        var chamberIds = visits.Select(v => v.ChamberId).Distinct().ToList();
        var doctors = await db.Doctors.AsNoTracking().Where(d => doctorIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.FullName, ct);
        var chambers = await db.Chambers.AsNoTracking().Where(c => chamberIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var seen = visits.Count(v => v.Status == EntryStatus.Completed);
        var noShows = visits.Count(v => v.Status == EntryStatus.NoShow);
        audit.Record(tenant.Value, "patient.viewed", "Patient", patient.Id, $"Viewed the visit history of {patient.FullName}");
        await db.SaveChangesAsync(ct);

        return new PatientHistory(patient.Id, patient.FullName, phone, patient.OwnerUserId is null ? "Walk-in" : "App",
            visits.Count, seen, noShows, ReportMath.NoShowRate(seen, noShows),
            visits.Select(v => new PatientVisit(v.Id, v.ScheduledStart, doctors.GetValueOrDefault(v.DoctorId, "Unknown doctor"),
                chambers.GetValueOrDefault(v.ChamberId, "Unknown chamber"), v.TokenNo, v.Status.ToString(), v.Source.ToString(), v.CalledAt,
                ReportMath.WaitMinutes(v.BookedAt, v.StartedAt, v.CalledAt) is { } w ? Math.Round(w, 1) : null,
                v is { CalledAt: not null, CompletedAt: not null } ? Math.Round((v.CompletedAt!.Value - v.CalledAt!.Value).TotalMinutes, 1) : null))
                .ToList());
    }
}

// ======================= Exports =======================

public enum ReportExport
{
    Doctors,
    Chambers,
    Sessions,
    Patients,
    Daily,
}

public sealed record CsvFile(string FileName, string Content);

public sealed record ExportReport(ReportExport Kind, ReportFilter Filter) : IQuery<CsvFile>;

/// <summary>CSV downloads of the same numbers the screens show. Every export is audited.</summary>
public sealed class ExportReportHandler(
    IQueryHandler<GetAnalytics, AnalyticsReport> analytics,
    IQueryHandler<ListSessionReports, SessionReportPage> sessions,
    IQueryHandler<ListPatientReports, PatientReportPage> patients,
    IAppDbContext db,
    ICurrentUser user,
    TenantCalendar calendar,
    AuditTrail audit) : IQueryHandler<ExportReport, CsvFile>
{
    private const int MaxRows = 5000;

    public async Task<Result<CsvFile>> HandleAsync(ExportReport query, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var f = query.Filter;
        var zone = await calendar.ZoneAsync(ct);
        DateTimeOffset Local(DateTimeOffset at) => TenantCalendar.Local(at, zone);
        var period = $"{f.From:yyyy-MM-dd}_to_{f.To:yyyy-MM-dd}";
        Result<CsvFile> file;

        switch (query.Kind)
        {
            case ReportExport.Doctors or ReportExport.Chambers or ReportExport.Daily:
                var report = await analytics.HandleAsync(new GetAnalytics(f), ct);
                if (!report.IsSuccess)
                {
                    return report.Error!;
                }

                var r = report.Value;
                file = query.Kind switch
                {
                    ReportExport.Doctors => new CsvFile($"chamberq-doctors-{period}.csv", Csv.Build(
                        ["Doctor", "Specialty", "Sessions", "Serials", "Seen", "No-shows", "No-show rate %", "Avg consultation (min)", "Avg wait (min)", "Avg start delay (min)"],
                        r.Doctors.Select(d => (IReadOnlyList<object?>)[d.Name, d.Specialty, d.Sessions, d.Serials, d.Seen, d.NoShows, d.NoShowRate,
                            d.AverageConsultMinutes, d.AverageWaitMinutes, d.AverageStartDelayMinutes]))),
                    ReportExport.Chambers => new CsvFile($"chamberq-chambers-{period}.csv", Csv.Build(
                        ["Chamber", "Sessions", "Serials", "Seen", "No-shows", "No-show rate %", "Avg wait (min)", "Capacity used %"],
                        r.Chambers.Select(c => (IReadOnlyList<object?>)[c.Name, c.Sessions, c.Serials, c.Seen, c.NoShows, c.NoShowRate, c.AverageWaitMinutes, c.Utilisation]))),
                    _ => new CsvFile($"chamberq-daily-{period}.csv", Csv.Build(
                        ["Date", "Serials", "Seen", "No-shows"],
                        r.Daily.Select(d => (IReadOnlyList<object?>)[d.Day, d.Serials, d.Seen, d.NoShows]))),
                };
                break;

            case ReportExport.Sessions:
                var page = await sessions.HandleAsync(new ListSessionReports(f, 0, MaxRows), ct);
                if (!page.IsSuccess)
                {
                    return page.Error!;
                }

                file = new CsvFile($"chamberq-sessions-{period}.csv", Csv.Build(
                    ["Start", "Doctor", "Chamber", "Status", "Serials", "Seen", "No-shows", "Start delay (min)", "Duration (min)", "Avg wait (min)"],
                    page.Value.Rows.Select(s => (IReadOnlyList<object?>)[Local(s.ScheduledStart), s.Doctor, s.Chamber, s.Status, s.Serials, s.Seen,
                        s.NoShows, s.StartDelayMinutes, s.DurationMinutes, s.AverageWaitMinutes])));
                break;

            default:
                var list = await patients.HandleAsync(new ListPatientReports(null, 0, MaxRows), ct);
                if (!list.IsSuccess)
                {
                    return list.Error!;
                }

                file = new CsvFile("chamberq-patients.csv", Csv.Build(
                    ["Patient", "Phone (masked)", "Booked via", "Visits", "Seen", "No-shows", "First visit", "Last visit"],
                    list.Value.Rows.Select(p => (IReadOnlyList<object?>)[p.Name, p.Phone, p.Kind, p.Visits, p.Seen, p.NoShows, Local(p.FirstVisit), Local(p.LastVisit)])));
                break;
        }

        audit.Record(tenant.Value, "report.exported", "Report", null, $"Exported the {query.Kind.ToString().ToLowerInvariant()} report ({f.From:d MMM} to {f.To:d MMM yyyy})");
        await db.SaveChangesAsync(ct);
        return file;
    }
}
