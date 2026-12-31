using System.Globalization;
using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Admin;
using ChamberQ.Application.Billing;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Doctors;

public sealed record SpecialtyView(string Key, string Name, string Category, string Icon, IReadOnlyList<string> Conditions, int Doctors);

public sealed record CatalogueView(IReadOnlyList<string> Categories, IReadOnlyList<SpecialtyView> Specialties, IReadOnlyList<string> Areas);

public sealed record UpcomingSession(Guid SessionId, DateTimeOffset Start, DateTimeOffset End, Guid ChamberId, string Chamber, string? Area, string Status,
    int Booked, int MaxPatients, int? NowServing);

/// <summary>Where a doctor sits. DistanceKm is from the patient, when they shared their location.</summary>
public sealed record ChamberInfo(Guid Id, string Name, string Address, string? Area, double? Latitude, double? Longitude, double? DistanceKm);

public sealed record DoctorCard(Guid DoctorId, string Name, string? Qualifications, string SpecialtyKey, string Specialty, int? ExperienceYears,
    string? Gender, int? Fee, string? Languages, string? PhotoUrl, IReadOnlyList<ChamberInfo> Chambers, UpcomingSession? NextSession, int UpcomingSessions);

public sealed record DoctorProfile(Guid DoctorId, string Name, string? Qualifications, string SpecialtyKey, string Specialty, string Category,
    int? ExperienceYears, string? Gender, int? Fee, string? Languages, string? Bio, string RegistrationNo, string? PhotoUrl,
    IReadOnlyList<string> TreatsConditions, IReadOnlyList<ChamberInfo> Chambers, IReadOnlyList<UpcomingSession> Sessions,
    IReadOnlyList<WeeklySitting> WeeklySittings);

/// <summary>A regular weekly sitting at a chamber, in the chamber's local time ("16:00").</summary>
public sealed record WeeklySitting(Guid ChamberId, DayOfWeek Day, string Start, string End);

/// <summary>A patient's position for "nearest first". Used for this request only: never stored or logged.</summary>
public readonly record struct PatientPosition(double Latitude, double Longitude)
{
    public static PatientPosition? From(double? lat, double? lng) =>
        lat is >= -90 and <= 90 && lng is >= -180 and <= 180 ? new PatientPosition(lat.Value, lng.Value) : null;
}

internal sealed record DirectoryEntry(Doctor Doctor, List<Chamber> Chambers, List<UpcomingSession> Sessions, string? Photo)
{
    /// <summary>The doctor's regular week at these chambers, Saturday first as in Bangladesh.</summary>
    public List<WeeklySitting> Weekly { get; init; } = [];

    /// <summary>Chambers nearest first (when the patient's position is known), each with its distance.</summary>
    public List<ChamberInfo> ChambersFrom(PatientPosition? from) => Chambers
        .Select(c => new ChamberInfo(c.Id, c.Name, c.Address, c.Area, c.Latitude, c.Longitude,
            from is { } p && c.HasLocation ? Math.Round(Geo.DistanceKm(p.Latitude, p.Longitude, c.Latitude!.Value, c.Longitude!.Value), 1) : null))
        .OrderBy(c => c.DistanceKm ?? double.MaxValue).ThenBy(c => c.Name)
        .ToList();
}

/// <summary>Loads bookable doctors once for both the search and the profile, so they always agree.</summary>
public sealed class DoctorDirectory(IAppDbContext db, IUserDirectory users, Entitlements entitlements, TimeProvider clock)
{
    public const int DaysAhead = 14;

    internal async Task<List<DirectoryEntry>> LoadAsync(Guid? onlyDoctor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var outOfService = await entitlements.TenantsOutOfServiceAsync(ct);
        var links = await db.ChamberStaff.AsNoTracking().Where(s => s.Role == StaffRole.Doctor)
            .Where(s => onlyDoctor == null || s.DoctorId == onlyDoctor)
            .Join(db.Chambers, s => s.ChamberId, c => c.Id, (s, c) => new { s.DoctorId, Chamber = c })
            .ToListAsync(ct);
        links = links.Where(l => !outOfService.Contains(l.Chamber.TenantId)).ToList();
        var doctorIds = links.Select(l => l.DoctorId).Distinct().ToList();
        var doctors = await db.Doctors.AsNoTracking().Where(d => doctorIds.Contains(d.Id)).ToListAsync(ct);

        var sessions = await db.Sessions.AsNoTracking()
            .Where(s => doctorIds.Contains(s.DoctorId) && s.ScheduledEnd > now && s.ScheduledStart < now.AddDays(DaysAhead)
                && (s.Status == SessionStatus.Open || s.Status == SessionStatus.InProgress || s.Status == SessionStatus.Paused))
            .OrderBy(s => s.ScheduledStart)
            .Select(s => new
            {
                s.Id,
                s.DoctorId,
                s.ChamberId,
                s.TenantId,
                s.ScheduledStart,
                s.ScheduledEnd,
                s.Status,
                s.MaxPatients,
                Booked = s.Entries.Count(e => e.Status != EntryStatus.Cancelled),
                NowServing = s.Entries.Where(e => e.Status == EntryStatus.Called).Select(e => (int?)e.TokenNo).FirstOrDefault(),
            })
            .ToListAsync(ct);
        var chambers = links.Select(l => l.Chamber).DistinctBy(c => c.Id).ToDictionary(c => c.Id);
        var photos = await users.GetPhotoVersionsAsync(doctors.Select(d => d.UserId).ToList(), ct);

        return doctors.Select(d => new DirectoryEntry(d,
            links.Where(l => l.DoctorId == d.Id).Select(l => l.Chamber).DistinctBy(c => c.Id).ToList(),
            sessions.Where(s => s.DoctorId == d.Id && chambers.ContainsKey(s.ChamberId) && !outOfService.Contains(s.TenantId))
                .Select(s => new UpcomingSession(s.Id, s.ScheduledStart, s.ScheduledEnd, s.ChamberId, chambers[s.ChamberId].Name, chambers[s.ChamberId].Area,
                    s.Status.ToString(), s.Booked, s.MaxPatients, s.NowServing)).ToList(),
            photos.TryGetValue(d.UserId, out var v) ? $"/api/doctors/{d.Id}/photo?v={v}" : null)).ToList();
    }

    internal async Task<List<WeeklySitting>> WeeklyAsync(DirectoryEntry entry, CancellationToken ct)
    {
        var chamberIds = entry.Chambers.Select(c => c.Id).ToList();
        var rows = await db.Schedules.AsNoTracking()
            .Where(s => s.DoctorId == entry.Doctor.Id && s.IsActive && chamberIds.Contains(s.ChamberId))
            .ToListAsync(ct);
        return rows
            .OrderBy(s => ((int)s.Day + 1) % 7).ThenBy(s => s.StartTime)
            .Select(s => new WeeklySitting(s.ChamberId, s.Day, s.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture),
                s.StartTime.AddMinutes(s.DurationMinutes).ToString("HH:mm", CultureInfo.InvariantCulture)))
            .ToList();
    }

    /// <summary>Neighbourhoods with at least one bookable chamber, for the area filter.</summary>
    public async Task<IReadOnlyList<string>> AreasAsync(CancellationToken ct)
    {
        var outOfService = await entitlements.TenantsOutOfServiceAsync(ct);
        var areas = await db.ChamberStaff.AsNoTracking().Where(s => s.Role == StaffRole.Doctor)
            .Join(db.Chambers, s => s.ChamberId, c => c.Id, (s, c) => c)
            .Where(c => c.Area != null)
            .Select(c => new { c.TenantId, Area = c.Area! })
            .Distinct()
            .ToListAsync(ct);
        return areas.Where(a => !outOfService.Contains(a.TenantId)).Select(a => a.Area).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();
    }
}

public sealed record GetCatalogue : IQuery<CatalogueView>;

public sealed class GetCatalogueHandler(IAppDbContext db, DoctorDirectory directory) : IQueryHandler<GetCatalogue, CatalogueView>
{
    public async Task<Result<CatalogueView>> HandleAsync(GetCatalogue query, CancellationToken ct)
    {
        var counts = await db.Doctors.AsNoTracking().GroupBy(d => d.SpecialtyKey)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return new CatalogueView(SpecialtyCatalog.Categories,
            SpecialtyCatalog.All.Select(s => new SpecialtyView(s.Key, s.Name, s.Category, s.Icon, s.Conditions, counts.GetValueOrDefault(s.Key))).ToList(),
            await directory.AreasAsync(ct));
    }
}

/// <summary>
/// The patient's "when" filter: today or tomorrow (by the chamber's own calendar), or a date they picked.
/// A session matches when it starts on that local day.
/// </summary>
public readonly record struct DayFilter(int? OffsetDays, DateOnly? Date)
{
    public static readonly Error Invalid = Error.Validation("doctors.when", "Choose today, tomorrow or a date.");

    /// <summary>"any" or empty: no filter (null). "today", "tomorrow" or "yyyy-MM-dd": that day. Anything else: invalid.</summary>
    public static Result<DayFilter?> Parse(string? when)
    {
        switch (when?.Trim().ToLowerInvariant())
        {
            case null or "" or "any":
                return (DayFilter?)null;
            case "today":
                return (DayFilter?)new DayFilter(0, null);
            case "tomorrow":
                return (DayFilter?)new DayFilter(1, null);
            default:
                return DateOnly.TryParseExact(when.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    ? (DayFilter?)new DayFilter(null, date)
                    : Invalid;
        }
    }

    public DateOnly TargetDay(DateTimeOffset now, TimeZoneInfo zone) => Date ?? TenantCalendar.LocalDay(now, zone).AddDays(OffsetDays ?? 0);

    public bool Matches(DateTimeOffset sessionStart, DateTimeOffset now, TimeZoneInfo zone) =>
        TenantCalendar.LocalDay(sessionStart, zone) == TargetDay(now, zone);
}

public sealed record FindDoctors(string? Query, string? SpecialtyKey, string? Category, string? Gender, string? When, int? MaxFee,
    string? Area = null, PatientPosition? Near = null, string? Sort = null) : IQuery<IReadOnlyList<DoctorCard>>;

/// <summary>
/// Search by doctor name, specialty, chamber, area or health problem ("diabetes" finds endocrinologists and
/// medicine specialists), filtered by category, gender, fee, area and availability, soonest or nearest first.
/// With an area or the patient's position, the card's next session is at the matching or nearest chamber,
/// so "Take serial" books where the patient wants to go.
/// </summary>
public sealed class FindDoctorsHandler(DoctorDirectory directory, TimeProvider clock) : IQueryHandler<FindDoctors, IReadOnlyList<DoctorCard>>
{
    public async Task<Result<IReadOnlyList<DoctorCard>>> HandleAsync(FindDoctors query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var all = await directory.LoadAsync(null, ct);
        var text = query.Query?.Trim() ?? string.Empty;
        var conditionMatches = text.Length >= 2 ? SpecialtyCatalog.MatchKeys(text).ToHashSet() : [];
        var day = DayFilter.Parse(query.When);
        if (!day.IsSuccess)
        {
            return day.Error!;
        }

        var zones = new Dictionary<string, TimeZoneInfo>();
        var area = string.IsNullOrWhiteSpace(query.Area) ? null : query.Area.Trim();
        var nearest = query.Sort == "nearest" && query.Near is not null;

        var cards = new List<(DoctorCard Card, double Distance)>();
        foreach (var x in all)
        {
            var d = x.Doctor;
            var chambers = x.ChambersFrom(query.Near)
                .Where(c => area is null || string.Equals(c.Area, area, StringComparison.OrdinalIgnoreCase)).ToList();
            // With a day chosen, only that day's sessions count, so the card's "Take serial" books on that day.
            var sessions = x.Sessions.Where(s => chambers.Any(c => c.Id == s.ChamberId)
                && (day.Value is not { } filter || filter.Matches(s.Start, now, ZoneOf(x, s.ChamberId, zones)))).ToList();
            var category = SpecialtyCatalog.Find(d.SpecialtyKey)?.Category;
            var match = chambers.Count > 0
                && (string.IsNullOrEmpty(query.SpecialtyKey) || d.SpecialtyKey == query.SpecialtyKey)
                && (string.IsNullOrEmpty(query.Category) || category == query.Category)
                && (string.IsNullOrEmpty(query.Gender) || string.Equals(d.Gender, query.Gender, StringComparison.OrdinalIgnoreCase))
                && (query.MaxFee is null || (d.ConsultationFee ?? 0) <= query.MaxFee)
                && (day.Value is null || sessions.Count > 0)
                && (text.Length < 2 || conditionMatches.Contains(d.SpecialtyKey)
                    || d.FullName.Contains(text, StringComparison.OrdinalIgnoreCase)
                    || d.Specialty.Contains(text, StringComparison.OrdinalIgnoreCase)
                    || (d.Qualifications?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)
                    || chambers.Any(c => c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                        || c.Address.Contains(text, StringComparison.OrdinalIgnoreCase)
                        || (c.Area?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)));
            if (!match)
            {
                continue;
            }

            // Next session at the nearest chamber that has one; otherwise the soonest anywhere.
            var next = nearest
                ? chambers.Select(c => sessions.FirstOrDefault(s => s.ChamberId == c.Id)).FirstOrDefault(s => s is not null)
                : sessions.FirstOrDefault();
            var card = new DoctorCard(d.Id, d.FullName, d.Qualifications, d.SpecialtyKey, d.Specialty, d.ExperienceYears(now.Year), d.Gender,
                d.ConsultationFee, d.Languages, x.Photo, chambers, next, sessions.Count);
            cards.Add((card, chambers[0].DistanceKm ?? double.MaxValue));
        }

        var ordered = nearest
            ? cards.OrderBy(c => c.Distance).ThenBy(c => c.Card.NextSession?.Start ?? DateTimeOffset.MaxValue)
            : cards.OrderBy(c => c.Card.NextSession?.Start ?? DateTimeOffset.MaxValue).ThenByDescending(c => c.Card.ExperienceYears ?? 0);
        return ordered.Take(100).Select(c => c.Card).ToList();
    }

    /// <summary>The chamber's time zone (Asia/Dhaka if it is missing or unknown on this server), looked up once per request.</summary>
    private static TimeZoneInfo ZoneOf(DirectoryEntry entry, Guid chamberId, Dictionary<string, TimeZoneInfo> cache)
    {
        var id = entry.Chambers.FirstOrDefault(c => c.Id == chamberId)?.TimeZone ?? "Asia/Dhaka";
        if (!cache.TryGetValue(id, out var zone))
        {
            zone = TimeZoneInfo.TryFindSystemTimeZoneById(id, out var found) ? found : TimeZoneInfo.FindSystemTimeZoneById("Asia/Dhaka");
            cache[id] = zone;
        }

        return zone;
    }
}

public sealed record GetDoctorProfile(Guid DoctorId, PatientPosition? Near = null) : IQuery<DoctorProfile>;

public sealed class GetDoctorProfileHandler(DoctorDirectory directory, TimeProvider clock) : IQueryHandler<GetDoctorProfile, DoctorProfile>
{
    public async Task<Result<DoctorProfile>> HandleAsync(GetDoctorProfile query, CancellationToken ct)
    {
        var found = (await directory.LoadAsync(query.DoctorId, ct)).FirstOrDefault();
        if (found is not null)
        {
            found = found with { Weekly = await directory.WeeklyAsync(found, ct) };
        }

        if (found is null)
        {
            return Error.NotFound("doctor.not_found", "That doctor isn't taking serials on ChamberQ.");
        }

        var d = found.Doctor;
        var specialty = SpecialtyCatalog.Find(d.SpecialtyKey);
        return new DoctorProfile(d.Id, d.FullName, d.Qualifications, d.SpecialtyKey, d.Specialty, specialty?.Category ?? "", d.ExperienceYears(clock.GetUtcNow().Year),
            d.Gender, d.ConsultationFee, d.Languages, d.Bio, d.RegistrationNo, found.Photo, specialty?.Conditions ?? [],
            found.ChambersFrom(query.Near), found.Sessions, found.Weekly);
    }
}

// ---------- The doctor's own profile ----------

public sealed record MyDoctorProfile(string FullName, string SpecialtyKey, string? Qualifications, int? PracticeSinceYear, string? Bio, string? Languages,
    int? ConsultationFee, string? Gender, string RegistrationNo);

public sealed record GetMyDoctorProfile : IQuery<MyDoctorProfile>;

public sealed class GetMyDoctorProfileHandler(IAppDbContext db, ICurrentUser user) : IQueryHandler<GetMyDoctorProfile, MyDoctorProfile>
{
    public async Task<Result<MyDoctorProfile>> HandleAsync(GetMyDoctorProfile query, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var d = await db.Doctors.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, ct);
        return d is null
            ? Error.NotFound("doctor.not_found", "Your account has no doctor profile.")
            : new MyDoctorProfile(d.FullName, d.SpecialtyKey, d.Qualifications, d.PracticeSinceYear, d.Bio, d.Languages, d.ConsultationFee, d.Gender, d.RegistrationNo);
    }
}

/// <summary>The public profile fields, edited by the doctor or by an admin of an organisation they work at.</summary>
public sealed record DoctorProfileInput(string SpecialtyKey, string? Qualifications, int? PracticeSinceYear, string? Bio, string? Languages,
    int? ConsultationFee, string? Gender)
{
    internal void ApplyTo(Doctor doctor)
    {
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        doctor.UpdateProfile(SpecialtyCatalog.Find(SpecialtyKey)!, Clean(Qualifications), PracticeSinceYear, Clean(Bio), Clean(Languages),
            ConsultationFee, Gender);
    }
}

public sealed class DoctorProfileInputValidator : AbstractValidator<DoctorProfileInput>
{
    public DoctorProfileInputValidator(TimeProvider clock)
    {
        RuleFor(x => x.SpecialtyKey).Must(k => SpecialtyCatalog.Find(k) is not null).WithMessage("Choose a specialty from the list.");
        RuleFor(x => x.Qualifications).MaximumLength(200);
        // Experience is entered in years and stored as the start year, so it grows by itself every year.
        RuleFor(x => x.PracticeSinceYear).InclusiveBetween(1950, clock.GetUtcNow().Year).When(x => x.PracticeSinceYear.HasValue)
            .WithMessage("Years of experience must be between 0 and 75.");
        RuleFor(x => x.Bio).MaximumLength(1000);
        RuleFor(x => x.Languages).MaximumLength(100);
        RuleFor(x => x.ConsultationFee).InclusiveBetween(0, 100_000).When(x => x.ConsultationFee.HasValue);
        RuleFor(x => x.Gender).Must(g => g is null or "female" or "male").WithMessage("Gender must be female, male or not set.");
    }
}

public sealed record UpdateMyDoctorProfile(DoctorProfileInput Profile) : ICommand<Done>;

public sealed class UpdateMyDoctorProfileValidator : AbstractValidator<UpdateMyDoctorProfile>
{
    public UpdateMyDoctorProfileValidator(TimeProvider clock) => RuleFor(x => x.Profile).SetValidator(new DoctorProfileInputValidator(clock));
}

public sealed class UpdateMyDoctorProfileHandler(IAppDbContext db, ICurrentUser user) : ICommandHandler<UpdateMyDoctorProfile, Done>
{
    public async Task<Result<Done>> HandleAsync(UpdateMyDoctorProfile command, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var doctor = await db.Doctors.SingleOrDefaultAsync(d => d.UserId == userId, ct);
        if (doctor is null)
        {
            return Error.NotFound("doctor.not_found", "Your account has no doctor profile.");
        }

        command.Profile.ApplyTo(doctor);
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}

// ---------- An admin editing a doctor's profile ----------
// Allowed only for doctors who work at one of the admin's own chambers (ChamberStaff is tenant-filtered),
// and audited, because the profile is what patients see everywhere.

public sealed record GetDoctorProfileForAdmin(Guid DoctorId) : IQuery<MyDoctorProfile>;

public sealed class GetDoctorProfileForAdminHandler(IAppDbContext db) : IQueryHandler<GetDoctorProfileForAdmin, MyDoctorProfile>
{
    public async Task<Result<MyDoctorProfile>> HandleAsync(GetDoctorProfileForAdmin query, CancellationToken ct)
    {
        var d = await AdminDoctor.FindAsync(db, query.DoctorId, track: false, ct);
        return d is null
            ? AdminDoctor.NotFound
            : new MyDoctorProfile(d.FullName, d.SpecialtyKey, d.Qualifications, d.PracticeSinceYear, d.Bio, d.Languages, d.ConsultationFee, d.Gender, d.RegistrationNo);
    }
}

public sealed record UpdateDoctorProfile(Guid DoctorId, DoctorProfileInput Profile) : ICommand<Done>;

public sealed class UpdateDoctorProfileValidator : AbstractValidator<UpdateDoctorProfile>
{
    public UpdateDoctorProfileValidator(TimeProvider clock) => RuleFor(x => x.Profile).SetValidator(new DoctorProfileInputValidator(clock));
}

public sealed class UpdateDoctorProfileHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit) : ICommandHandler<UpdateDoctorProfile, Done>
{
    public async Task<Result<Done>> HandleAsync(UpdateDoctorProfile command, CancellationToken ct)
    {
        var tenant = user.TenantId;
        var doctor = tenant is null ? null : await AdminDoctor.FindAsync(db, command.DoctorId, track: true, ct);
        if (doctor is null)
        {
            return AdminDoctor.NotFound;
        }

        command.Profile.ApplyTo(doctor);
        audit.Record(tenant!.Value, "doctor.profile_updated", "Doctor", doctor.Id, $"Updated the public profile of {doctor.FullName}");
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}

internal static class AdminDoctor
{
    public static readonly Error NotFound = Error.NotFound("admin.doctor_not_found", "That doctor doesn't work at your organisation.");

    /// <summary>The doctor, if they work at one of the current organisation's chambers.</summary>
    public static async Task<Doctor?> FindAsync(IAppDbContext db, Guid doctorId, bool track, CancellationToken ct)
    {
        var worksHere = await db.ChamberStaff.AnyAsync(s => s.DoctorId == doctorId && s.Role == StaffRole.Doctor, ct);
        if (!worksHere)
        {
            return null;
        }

        var doctors = track ? db.Doctors : db.Doctors.AsNoTracking();
        return await doctors.SingleOrDefaultAsync(d => d.Id == doctorId, ct);
    }
}
