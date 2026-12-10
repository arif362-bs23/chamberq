using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Queue;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Admin;

public sealed record ScheduleRow(Guid Id, Guid DoctorId, string Doctor, Guid ChamberId, string Chamber, DayOfWeek Day, TimeOnly StartTime,
    int DurationMinutes, int MaxPatients);

public sealed record ListSchedules : IQuery<IReadOnlyList<ScheduleRow>>;

public sealed class ListSchedulesHandler(IAppDbContext db, ICurrentUser user) : IQueryHandler<ListSchedules, IReadOnlyList<ScheduleRow>>
{
    public async Task<Result<IReadOnlyList<ScheduleRow>>> HandleAsync(ListSchedules query, CancellationToken ct)
    {
        if (!AdminErrors.Tenant(user).IsSuccess)
        {
            return AdminErrors.NoOrganization;
        }

        var rows = await db.Schedules.AsNoTracking().Where(s => s.IsActive)
            .Join(db.Doctors, s => s.DoctorId, d => d.Id, (s, d) => new { s, Doctor = d.FullName })
            .Join(db.Chambers, x => x.s.ChamberId, c => c.Id, (x, c) => new ScheduleRow(x.s.Id, x.s.DoctorId, x.Doctor, c.Id, c.Name,
                x.s.Day, x.s.StartTime, x.s.DurationMinutes, x.s.MaxPatients))
            .ToListAsync(ct);
        // Week order for Bangladesh: Saturday first.
        return rows.OrderBy(r => r.Doctor).ThenBy(r => ((int)r.Day + 1) % 7).ThenBy(r => r.StartTime).ToList();
    }
}

public sealed record CreateSchedule(Guid DoctorId, Guid ChamberId, IReadOnlyList<DayOfWeek> Days, TimeOnly StartTime, int DurationMinutes, int MaxPatients)
    : ICommand<int>;

public sealed class CreateScheduleValidator : AbstractValidator<CreateSchedule>
{
    public CreateScheduleValidator()
    {
        RuleFor(x => x.DoctorId).NotEmpty();
        RuleFor(x => x.ChamberId).NotEmpty();
        RuleFor(x => x.Days).NotEmpty().WithMessage("Choose at least one day.");
        RuleForEach(x => x.Days).IsInEnum();
        RuleFor(x => x.DurationMinutes).InclusiveBetween(15, 720);
        RuleFor(x => x.MaxPatients).InclusiveBetween(1, 300);
    }
}

/// <summary>Adds a weekly sitting (one per chosen day) and opens its sessions for the coming week straight away.</summary>
public sealed class CreateScheduleHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit, SessionScheduler scheduler)
    : ICommandHandler<CreateSchedule, int>
{
    private static readonly Error Overlap = Error.Conflict("schedule.overlap", "This doctor already has a sitting at that chamber on that day and time.");

    public async Task<Result<int>> HandleAsync(CreateSchedule command, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var worksThere = await db.ChamberStaff.AnyAsync(s => s.DoctorId == command.DoctorId && s.ChamberId == command.ChamberId
            && s.Role == StaffRole.Doctor, ct);
        if (!worksThere)
        {
            return AdminErrors.DoctorNotFound;
        }

        var days = command.Days.Distinct().ToList();
        var clash = await db.Schedules.AnyAsync(s => s.IsActive && s.DoctorId == command.DoctorId && s.ChamberId == command.ChamberId
            && days.Contains(s.Day) && s.StartTime == command.StartTime, ct);
        if (clash)
        {
            return Overlap;
        }

        foreach (var day in days)
        {
            db.Schedules.Add(new ChamberSchedule(tenant.Value, command.DoctorId, command.ChamberId, day, command.StartTime,
                command.DurationMinutes, command.MaxPatients));
        }

        var doctor = await db.Doctors.Where(d => d.Id == command.DoctorId).Select(d => d.FullName).SingleAsync(ct);
        audit.Record(tenant.Value, "schedule.created", "Schedule", null,
            $"Scheduled {doctor} on {string.Join(", ", days.Select(d => d.ToString()[..3]))} at {command.StartTime:h\\:mm tt}");
        await db.SaveChangesAsync(ct);
        await scheduler.OpenUpcomingAsync(ct);
        return days.Count;
    }
}

public sealed record RemoveSchedule(Guid ScheduleId) : ICommand<Done>;

/// <summary>Stops future sessions; sessions already opened (and their serials) are kept.</summary>
public sealed class RemoveScheduleHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit) : ICommandHandler<RemoveSchedule, Done>
{
    public async Task<Result<Done>> HandleAsync(RemoveSchedule command, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var schedule = await db.Schedules.SingleOrDefaultAsync(s => s.Id == command.ScheduleId, ct);
        if (schedule is null)
        {
            return Error.NotFound("schedule.not_found", "That schedule does not exist.");
        }

        schedule.Deactivate();
        audit.Record(tenant.Value, "schedule.removed", "Schedule", schedule.Id, $"Removed the {schedule.Day} {schedule.StartTime:h\\:mm tt} sitting");
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}

/// <summary>
/// Opens sessions from weekly schedules for the next <see cref="DaysAhead"/> days. Safe to run any number
/// of times: a session that exists for that doctor, chamber and start time is never opened twice
/// (also guaranteed by a unique index).
/// </summary>
public sealed class SessionScheduler(IAppDbContext db, TimeProvider clock, Billing.Entitlements entitlements)
{
    public const int DaysAhead = 7;

    public async Task<int> OpenUpcomingAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var outOfService = await entitlements.TenantsOutOfServiceAsync(ct);
        var schedules = (await db.Schedules.AsNoTracking().Where(s => s.IsActive).ToListAsync(ct))
            .Where(s => !outOfService.Contains(s.TenantId)).ToList();
        if (schedules.Count == 0)
        {
            return 0;
        }

        var chambers = await db.Chambers.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        var paces = await db.Doctors.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.DefaultPaceSeconds, ct);
        var horizon = now.AddDays(DaysAhead + 1);
        var existing = (await db.Sessions.AsNoTracking().Where(s => s.ScheduledStart >= now.AddDays(-1) && s.ScheduledStart < horizon)
            .Select(s => new { s.DoctorId, s.ChamberId, s.ScheduledStart }).ToListAsync(ct))
            .Select(s => (s.DoctorId, s.ChamberId, s.ScheduledStart.UtcTicks)).ToHashSet();

        var opened = 0;
        foreach (var schedule in schedules)
        {
            if (!chambers.TryGetValue(schedule.ChamberId, out var chamber) || !paces.TryGetValue(schedule.DoctorId, out var pace))
            {
                continue;
            }

            var zone = TimeZoneInfo.FindSystemTimeZoneById(chamber.TimeZone);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
            foreach (var start in ScheduleCalendar.Occurrences(schedule.Day, schedule.StartTime, today, DaysAhead, zone))
            {
                var end = start.AddMinutes(schedule.DurationMinutes);
                if (end <= now || !existing.Add((schedule.DoctorId, schedule.ChamberId, start.UtcTicks)))
                {
                    continue; // already over, or already opened
                }

                var session = ConsultationSession.Open(schedule.TenantId, schedule.DoctorId, schedule.ChamberId, start, end, schedule.MaxPatients,
                    TimeSpan.FromSeconds(pace), chamber.RequiresCheckIn, schedule.Id);
                if (session.IsSuccess)
                {
                    db.Sessions.Add(session.Value);
                    opened++;
                }
            }
        }

        await db.SaveChangesAsync(ct);
        return opened;
    }
}

/// <summary>
/// Tidies up sessions nobody finished: a started session that is long past its end and idle is closed;
/// one that never started is cancelled and its patients are told. Runs in the background.
/// </summary>
public sealed class SessionHousekeeping(IAppDbContext db, ISessionWorkspace workspace, TimeProvider clock, PacePolicy pace)
{
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(60);

    public async Task<int> TidyAsync(CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow() - Grace;
        var candidates = await db.Sessions.AsNoTracking()
            .Where(s => (s.Status == SessionStatus.Open || s.Status == SessionStatus.InProgress || s.Status == SessionStatus.Paused)
                && s.ScheduledEnd < cutoff)
            .Select(s => s.Id).Take(100).ToListAsync(ct);

        var tidied = 0;
        foreach (var id in candidates)
        {
            var result = await workspace.ExecuteAsync<bool>(id, s =>
            {
                var now = clock.GetUtcNow();
                Result outcome = s.Status == SessionStatus.Open
                    ? s.Cancel(now)
                    : s.IsForgotten(now, Grace) ? s.Close(now, pace) : QueueErrors.InvalidTransition;
                return Task.FromResult<Result<bool>>(outcome.IsSuccess ? true : outcome.Error!);
            }, ct);
            if (result.IsSuccess)
            {
                tidied++;
            }
        }

        return tidied;
    }
}
