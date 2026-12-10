using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Security;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Admin;

internal static class AdminErrors
{
    public static readonly Error NoOrganization = Error.Forbidden("admin.no_organization", "Your account is not an administrator of any organisation.");
    public static readonly Error ChamberNotFound = Error.NotFound("admin.chamber_not_found", "That chamber does not exist in your organisation.");
    public static readonly Error DoctorNotFound = Error.NotFound("admin.doctor_not_found", "That doctor does not work at that chamber in your organisation.");
    public static readonly Error StaffNotFound = Error.NotFound("admin.staff_not_found", "That staff member does not belong to your organisation.");
    public static readonly Error DuplicateRegistration = Error.Conflict("admin.duplicate_registration", "A doctor with this registration number already exists.");

    /// <summary>Every admin query and command is scoped to the admin's own organisation, taken from the sign-in cookie.</summary>
    public static Result<Guid> Tenant(ICurrentUser user) => user.TenantId is { } id ? id : NoOrganization;
}

// ======================= Dashboard =======================

public sealed record DailyCount(DateOnly Day, int Seen);

public sealed record DoctorToday(Guid DoctorId, string Name, string Specialty, int Sessions, int Seen, int Waiting, bool Live);

public sealed record AdminOverview(
    string Organization,
    int Doctors,
    int Assistants,
    int Chambers,
    int SessionsToday,
    int LiveSessions,
    int PatientsToday,
    int SeenToday,
    int WaitingNow,
    int NoShowsToday,
    double? AverageWaitMinutes,
    double? AverageConsultMinutes,
    IReadOnlyList<DailyCount> LastSevenDays,
    IReadOnlyList<DoctorToday> DoctorsToday);

public sealed record GetAdminOverview : IQuery<AdminOverview>;

public sealed class GetAdminOverviewHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<GetAdminOverview, AdminOverview>
{
    public async Task<Result<AdminOverview>> HandleAsync(GetAdminOverview query, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var tenantId = tenant.Value;
        var org = await db.Organizations.Where(o => o.Id == tenantId).Select(o => o.Name).SingleAsync(ct);
        var zoneId = await db.Chambers.OrderBy(c => c.Name).Select(c => c.TimeZone).FirstOrDefaultAsync(ct) ?? "Asia/Dhaka";
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);

        // "Today" is the organisation's local day, not the server's UTC day.
        var localNow = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone);
        var localDayStart = new DateTimeOffset(localNow.Date, localNow.Offset);
        var localWeekStart = localDayStart.AddDays(-6);

        // The database stores UTC; query boundaries must be UTC instants too.
        var dayStart = localDayStart.ToUniversalTime();
        var dayEnd = localDayStart.AddDays(1).ToUniversalTime();
        var weekStart = localWeekStart.ToUniversalTime();

        var staff = await db.ChamberStaff.AsNoTracking().ToListAsync(ct); // tenant filter applies
        var doctorIds = staff.Where(s => s.Role == StaffRole.Doctor).Select(s => s.DoctorId).Distinct().ToList();
        var doctors = await db.Doctors.AsNoTracking().Where(d => doctorIds.Contains(d.Id)).ToListAsync(ct);

        var sessions = await db.Sessions.AsNoTracking().Include(s => s.Entries)
            .Where(s => (s.ScheduledStart >= dayStart && s.ScheduledStart < dayEnd)
                || s.Status == SessionStatus.InProgress || s.Status == SessionStatus.Paused)
            .ToListAsync(ct);
        var entries = sessions.SelectMany(s => s.Entries.Select(e => (Session: s, Entry: e))).ToList();
        bool IsLive(ConsultationSession s) => s.Status is SessionStatus.InProgress or SessionStatus.Paused;

        // Waiting time counts from when the doctor started (or from booking, if later), not from booking hours earlier.
        var waits = entries.Where(x => x.Entry.CalledAt is not null && x.Session.StartedAt is not null)
            .Select(x => (x.Entry.CalledAt!.Value - Later(x.Entry.BookedAt, x.Session.StartedAt!.Value)).TotalMinutes)
            .Where(m => m >= 0)
            .ToList();
        var consults = entries.Where(x => x.Entry is { CalledAt: not null, CompletedAt: not null })
            .Select(x => (x.Entry.CompletedAt!.Value - x.Entry.CalledAt!.Value).TotalMinutes)
            .ToList();

        var completedThisWeek = await db.QueueEntries.AsNoTracking()
            .Where(e => e.Status == EntryStatus.Completed && e.CompletedAt >= weekStart && e.CompletedAt < dayEnd)
            .Select(e => e.CompletedAt!.Value)
            .ToListAsync(ct);
        var perDay = Enumerable.Range(0, 7)
            .Select(i => DateOnly.FromDateTime(localWeekStart.AddDays(i).Date))
            .Select(day => new DailyCount(day, completedThisWeek.Count(at => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).Date) == day)))
            .ToList();

        var doctorsToday = doctors.OrderBy(d => d.FullName).Select(d =>
        {
            var mine = sessions.Where(s => s.DoctorId == d.Id).ToList();
            return new DoctorToday(d.Id, d.FullName, d.Specialty, mine.Count,
                mine.Sum(s => s.Entries.Count(e => e.Status == EntryStatus.Completed)),
                mine.Where(IsLive).Sum(s => s.Waiting.Count()),
                mine.Any(IsLive));
        }).ToList();

        return new AdminOverview(
            org,
            doctors.Count,
            staff.Where(s => s.Role == StaffRole.Assistant).Select(s => s.UserId).Distinct().Count(),
            await db.Chambers.CountAsync(ct),
            sessions.Count(s => s.ScheduledStart >= dayStart),
            sessions.Count(IsLive),
            entries.Count(x => x.Entry.Status != EntryStatus.Cancelled),
            entries.Count(x => x.Entry.Status == EntryStatus.Completed),
            sessions.Where(IsLive).Sum(s => s.Waiting.Count()),
            entries.Count(x => x.Entry.Status == EntryStatus.NoShow),
            waits.Count > 0 ? Math.Round(waits.Average(), 1) : null,
            consults.Count > 0 ? Math.Round(consults.Average(), 1) : null,
            perDay,
            doctorsToday);
    }

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}

// ======================= Chambers =======================

public sealed record ChamberRow(Guid Id, string Name, string Address, string TimeZone, bool RequiresCheckIn, int Doctors, int Assistants,
    string? Area, double? Latitude, double? Longitude);

public sealed record ListChambers : IQuery<IReadOnlyList<ChamberRow>>;

public sealed class ListChambersHandler(IAppDbContext db, ICurrentUser user) : IQueryHandler<ListChambers, IReadOnlyList<ChamberRow>>
{
    public async Task<Result<IReadOnlyList<ChamberRow>>> HandleAsync(ListChambers query, CancellationToken ct)
    {
        if (!AdminErrors.Tenant(user).IsSuccess)
        {
            return AdminErrors.NoOrganization;
        }

        var rows = await db.Chambers.AsNoTracking().OrderBy(c => c.Name)
            .Select(c => new ChamberRow(c.Id, c.Name, c.Address, c.TimeZone, c.RequiresCheckIn,
                db.ChamberStaff.Where(s => s.ChamberId == c.Id && s.Role == StaffRole.Doctor).Select(s => s.DoctorId).Distinct().Count(),
                db.ChamberStaff.Where(s => s.ChamberId == c.Id && s.Role == StaffRole.Assistant).Select(s => s.UserId).Distinct().Count(),
                c.Area, c.Latitude, c.Longitude))
            .ToListAsync(ct);
        return rows;
    }
}

public sealed record CreateChamber(string Name, string Address, bool RequiresCheckIn, string? Area = null, double? Latitude = null, double? Longitude = null)
    : ICommand<Guid>;

/// <summary>Shared rules for a chamber's area and map position (both coordinates or neither).</summary>
internal static class LocationRules
{
    public static void Apply<T>(AbstractValidator<T> v, Func<T, string?> area, Func<T, double?> lat, Func<T, double?> lng)
    {
        v.RuleFor(x => area(x)).MaximumLength(80).OverridePropertyName("Area");
        v.RuleFor(x => lat(x)).InclusiveBetween(-90, 90).OverridePropertyName("Latitude");
        v.RuleFor(x => lng(x)).InclusiveBetween(-180, 180).OverridePropertyName("Longitude");
        v.RuleFor(x => x).Must(x => lat(x).HasValue == lng(x).HasValue).OverridePropertyName("Latitude")
            .WithMessage("Enter both latitude and longitude, or neither.");
    }
}

public sealed class CreateChamberValidator : AbstractValidator<CreateChamber>
{
    public CreateChamberValidator()
    {
        RuleFor(x => x.Name).NotEmpty().Length(2, 150);
        RuleFor(x => x.Address).NotEmpty().Length(5, 300);
        LocationRules.Apply(this, x => x.Area, x => x.Latitude, x => x.Longitude);
    }
}

public sealed class CreateChamberHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit, Billing.Entitlements entitlements)
    : ICommandHandler<CreateChamber, Guid>
{
    public async Task<Result<Guid>> HandleAsync(CreateChamber command, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var allowed = await entitlements.EnsureCanAddChamberAsync(tenant.Value, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        var chamber = new Chamber(tenant.Value, command.Name.Trim(), command.Address.Trim(), "Asia/Dhaka");
        chamber.SetCheckInRequired(command.RequiresCheckIn);
        chamber.SetLocation(command.Area, command.Latitude, command.Longitude);
        db.Chambers.Add(chamber);
        audit.Record(tenant.Value, "chamber.created", "Chamber", chamber.Id, $"Added chamber {chamber.Name}");
        await db.SaveChangesAsync(ct);
        return chamber.Id;
    }
}

public sealed record SetChamberLocation(Guid ChamberId, string? Area, double? Latitude, double? Longitude) : ICommand<Done>;

public sealed class SetChamberLocationValidator : AbstractValidator<SetChamberLocation>
{
    public SetChamberLocationValidator() => LocationRules.Apply(this, x => x.Area, x => x.Latitude, x => x.Longitude);
}

/// <summary>Where the chamber is on the map, so patients can find the nearest one and get directions.</summary>
public sealed class SetChamberLocationHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit) : ICommandHandler<SetChamberLocation, Done>
{
    public async Task<Result<Done>> HandleAsync(SetChamberLocation command, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var chamber = await db.Chambers.SingleOrDefaultAsync(c => c.Id == command.ChamberId, ct);
        if (chamber is null)
        {
            return AdminErrors.ChamberNotFound;
        }

        chamber.SetLocation(command.Area, command.Latitude, command.Longitude);
        audit.Record(tenant.Value, "chamber.location", "Chamber", chamber.Id, $"Updated the location of {chamber.Name}");
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}

public sealed record SetChamberCheckIn(Guid ChamberId, bool Required) : ICommand<Done>;

public sealed class SetChamberCheckInHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit) : ICommandHandler<SetChamberCheckIn, Done>
{
    public async Task<Result<Done>> HandleAsync(SetChamberCheckIn command, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var chamber = await db.Chambers.SingleOrDefaultAsync(c => c.Id == command.ChamberId, ct);
        if (chamber is null)
        {
            return AdminErrors.ChamberNotFound;
        }

        chamber.SetCheckInRequired(command.Required);
        audit.Record(tenant.Value, "chamber.check_in_policy", "Chamber", chamber.Id,
            $"{(command.Required ? "Required" : "Stopped requiring")} check-in at {chamber.Name}");
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}

// ======================= Staff =======================

public sealed record CreatedStaff(Guid UserId, string Name, string Email, string TemporaryPassword);

public sealed record StaffChamber(Guid ChamberId, string ChamberName);

public sealed record DoctorRow(Guid DoctorId, Guid UserId, string Name, string Specialty, string RegistrationNo, string? Email,
    int PaceMinutes, IReadOnlyList<StaffChamber> Chambers, bool MustChangePassword, bool LockedOut);

public sealed record ListDoctors : IQuery<IReadOnlyList<DoctorRow>>;

public sealed class ListDoctorsHandler(IAppDbContext db, ICurrentUser user, IStaffAccounts accounts)
    : IQueryHandler<ListDoctors, IReadOnlyList<DoctorRow>>
{
    public async Task<Result<IReadOnlyList<DoctorRow>>> HandleAsync(ListDoctors query, CancellationToken ct)
    {
        if (!AdminErrors.Tenant(user).IsSuccess)
        {
            return AdminErrors.NoOrganization;
        }

        var links = await db.ChamberStaff.AsNoTracking().Where(s => s.Role == StaffRole.Doctor)
            .Join(db.Chambers, s => s.ChamberId, c => c.Id, (s, c) => new { s.DoctorId, c.Id, c.Name })
            .ToListAsync(ct);
        var ids = links.Select(l => l.DoctorId).Distinct().ToList();
        var doctors = await db.Doctors.AsNoTracking().Where(d => ids.Contains(d.Id)).OrderBy(d => d.FullName).ToListAsync(ct);
        var info = await accounts.DescribeAsync(doctors.Select(d => d.UserId).ToList(), ct);

        return doctors.Select(d =>
        {
            info.TryGetValue(d.UserId, out var account);
            return new DoctorRow(d.Id, d.UserId, d.FullName, d.Specialty, d.RegistrationNo, account?.Email,
                (int)Math.Round(d.DefaultPaceSeconds / 60.0),
                links.Where(l => l.DoctorId == d.Id).Select(l => new StaffChamber(l.Id, l.Name)).OrderBy(c => c.ChamberName).ToList(),
                account?.MustChangePassword ?? false, account?.LockedOut ?? false);
        }).ToList();
    }
}

public sealed record CreateDoctor(string FullName, string Specialty, string RegistrationNo, string Email,
    IReadOnlyList<Guid> ChamberIds, int PaceMinutes) : ICommand<CreatedStaff>;

public sealed class CreateDoctorValidator : AbstractValidator<CreateDoctor>
{
    public CreateDoctorValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().Length(2, 100);
        RuleFor(x => x.Specialty).Must(k => SpecialtyCatalog.Find(k) is not null).WithMessage("Choose a specialty from the list.");
        RuleFor(x => x.RegistrationNo).NotEmpty().Length(3, 40).Matches("^[A-Za-z0-9/-]+$")
            .WithMessage("The registration number may contain letters, digits, '-' and '/'.");
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.ChamberIds).NotEmpty().WithMessage("Choose at least one chamber.").Must(ids => ids.Count <= 20);
        RuleFor(x => x.PaceMinutes).InclusiveBetween(2, 60);
    }
}

public sealed class CreateDoctorHandler(IAppDbContext db, ICurrentUser user, IStaffAccounts accounts, ITransactionRunner tx, AuditTrail audit,
    Billing.Entitlements entitlements)
    : ICommandHandler<CreateDoctor, CreatedStaff>
{
    public async Task<Result<CreatedStaff>> HandleAsync(CreateDoctor command, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var tenantId = tenant.Value;
        var chamberIds = command.ChamberIds.Distinct().ToList();
        var registration = command.RegistrationNo.Trim().ToUpperInvariant();
        var name = command.FullName.Trim();
        var email = command.Email.Trim();

        return await tx.RunAsync<CreatedStaff>(async () =>
        {
            var chambers = await db.Chambers.Where(c => chamberIds.Contains(c.Id)).ToListAsync(ct);
            if (chambers.Count != chamberIds.Count)
            {
                return AdminErrors.ChamberNotFound;
            }

            if (await db.Doctors.AnyAsync(d => d.RegistrationNo == registration, ct))
            {
                return AdminErrors.DuplicateRegistration;
            }

            var allowed = await entitlements.EnsureCanAddDoctorAsync(tenantId, ct);
            if (!allowed.IsSuccess)
            {
                return allowed.Error!;
            }

            var account = await accounts.CreateAsync(email, name, Roles.Doctor, ct);
            if (!account.IsSuccess)
            {
                return account.Error!;
            }

            var specialty = SpecialtyCatalog.Find(command.Specialty)!;
            var doctor = new Doctor(account.Value.UserId, name, specialty.Name, registration, TimeSpan.FromMinutes(command.PaceMinutes));
            doctor.SetSpecialty(specialty);
            db.Doctors.Add(doctor);
            foreach (var chamber in chambers)
            {
                db.ChamberStaff.Add(new ChamberStaff(tenantId, account.Value.UserId, chamber.Id, doctor.Id, StaffRole.Doctor));
            }

            audit.Record(tenantId, "doctor.created", "Doctor", doctor.Id,
                $"Added {name} ({registration}) at {string.Join(", ", chambers.Select(c => c.Name))}");
            await db.SaveChangesAsync(ct);
            return new CreatedStaff(account.Value.UserId, name, email, account.Value.TemporaryPassword);
        }, ct);
    }
}

public sealed record AssistantRow(Guid UserId, string Name, string? Email, string DoctorName, string ChamberName,
    bool MustChangePassword, bool LockedOut);

public sealed record ListAssistants : IQuery<IReadOnlyList<AssistantRow>>;

public sealed class ListAssistantsHandler(IAppDbContext db, ICurrentUser user, IStaffAccounts accounts)
    : IQueryHandler<ListAssistants, IReadOnlyList<AssistantRow>>
{
    public async Task<Result<IReadOnlyList<AssistantRow>>> HandleAsync(ListAssistants query, CancellationToken ct)
    {
        if (!AdminErrors.Tenant(user).IsSuccess)
        {
            return AdminErrors.NoOrganization;
        }

        var rows = await db.ChamberStaff.AsNoTracking().Where(s => s.Role == StaffRole.Assistant)
            .Join(db.Doctors, s => s.DoctorId, d => d.Id, (s, d) => new { s.UserId, s.ChamberId, Doctor = d.FullName })
            .Join(db.Chambers, x => x.ChamberId, c => c.Id, (x, c) => new { x.UserId, x.Doctor, Chamber = c.Name })
            .ToListAsync(ct);
        var info = await accounts.DescribeAsync(rows.Select(r => r.UserId).Distinct().ToList(), ct);

        return rows.Select(r =>
        {
            info.TryGetValue(r.UserId, out var account);
            return new AssistantRow(r.UserId, account?.FullName ?? account?.Email ?? "Assistant", account?.Email, r.Doctor, r.Chamber,
                account?.MustChangePassword ?? false, account?.LockedOut ?? false);
        }).OrderBy(r => r.Name).ToList();
    }
}

public sealed record CreateAssistant(string FullName, string Email, Guid DoctorId, Guid ChamberId) : ICommand<CreatedStaff>;

public sealed class CreateAssistantValidator : AbstractValidator<CreateAssistant>
{
    public CreateAssistantValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().Length(2, 100);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.DoctorId).NotEmpty();
        RuleFor(x => x.ChamberId).NotEmpty();
    }
}

public sealed class CreateAssistantHandler(IAppDbContext db, ICurrentUser user, IStaffAccounts accounts, ITransactionRunner tx, AuditTrail audit)
    : ICommandHandler<CreateAssistant, CreatedStaff>
{
    public async Task<Result<CreatedStaff>> HandleAsync(CreateAssistant command, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var tenantId = tenant.Value;
        var name = command.FullName.Trim();
        var email = command.Email.Trim();

        return await tx.RunAsync<CreatedStaff>(async () =>
        {
            // The doctor must already work at that chamber in this organisation.
            var doctorWorksThere = await db.ChamberStaff.AnyAsync(s => s.DoctorId == command.DoctorId
                && s.ChamberId == command.ChamberId && s.Role == StaffRole.Doctor, ct);
            if (!doctorWorksThere)
            {
                return AdminErrors.DoctorNotFound;
            }

            var account = await accounts.CreateAsync(email, name, Roles.Assistant, ct);
            if (!account.IsSuccess)
            {
                return account.Error!;
            }

            db.ChamberStaff.Add(new ChamberStaff(tenantId, account.Value.UserId, command.ChamberId, command.DoctorId, StaffRole.Assistant));
            var context = await db.Doctors.Where(d => d.Id == command.DoctorId).Select(d => d.FullName).SingleAsync(ct);
            audit.Record(tenantId, "assistant.created", "Assistant", account.Value.UserId, $"Added {name} as assistant to {context}");
            await db.SaveChangesAsync(ct);
            return new CreatedStaff(account.Value.UserId, name, email, account.Value.TemporaryPassword);
        }, ct);
    }
}

public sealed record ResetStaffPassword(Guid UserId) : ICommand<CreatedStaff>;

public sealed class ResetStaffPasswordHandler(IAppDbContext db, ICurrentUser user, IStaffAccounts accounts, ITransactionRunner tx, AuditTrail audit)
    : ICommandHandler<ResetStaffPassword, CreatedStaff>
{
    public async Task<Result<CreatedStaff>> HandleAsync(ResetStaffPassword command, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        // Only staff of this organisation, and never the admin's own account (they use Change password).
        if (command.UserId == user.UserId || !await db.ChamberStaff.AnyAsync(s => s.UserId == command.UserId, ct))
        {
            return AdminErrors.StaffNotFound;
        }

        return await tx.RunAsync<CreatedStaff>(async () =>
        {
            var reset = await accounts.ResetPasswordAsync(command.UserId, ct);
            if (!reset.IsSuccess)
            {
                return reset.Error!;
            }

            var info = (await accounts.DescribeAsync([command.UserId], ct))[command.UserId];
            var name = info.FullName ?? info.Email ?? "staff member";
            audit.Record(tenant.Value, "staff.password_reset", "User", command.UserId, $"Reset the password of {name}");
            await db.SaveChangesAsync(ct);
            return new CreatedStaff(command.UserId, name, info.Email ?? string.Empty, reset.Value);
        }, ct);
    }
}

// ======================= Activity =======================

public sealed record ActivityRow(long Id, DateTimeOffset At, string Actor, string Action, string Summary);

public sealed record GetRecentActivity : IQuery<IReadOnlyList<ActivityRow>>;

public sealed class GetRecentActivityHandler(IAppDbContext db, ICurrentUser user, IStaffAccounts accounts)
    : IQueryHandler<GetRecentActivity, IReadOnlyList<ActivityRow>>
{
    public async Task<Result<IReadOnlyList<ActivityRow>>> HandleAsync(GetRecentActivity query, CancellationToken ct)
    {
        if (!AdminErrors.Tenant(user).IsSuccess)
        {
            return AdminErrors.NoOrganization;
        }

        var rows = await db.AuditEntries.AsNoTracking().OrderByDescending(a => a.Id).Take(50).ToListAsync(ct);
        var actors = await accounts.DescribeAsync(rows.Where(r => r.ActorUserId != null).Select(r => r.ActorUserId!.Value).Distinct().ToList(), ct);
        return rows.Select(r => new ActivityRow(r.Id, r.OccurredAt,
            r.ActorUserId is { } a && actors.TryGetValue(a, out var who) ? who.FullName ?? who.Email ?? "Someone" : "System",
            r.Action, r.Summary)).ToList();
    }
}
