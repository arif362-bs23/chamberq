using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Scheduling;

/// <summary>
/// A doctor's regular weekly sitting at a chamber, for example "Sundays 5:00 PM, 3 hours, 40 patients".
/// Sessions are opened from it automatically, so nobody has to create them by hand each day.
/// </summary>
public sealed class ChamberSchedule : Entity, ITenantOwned
{
    private ChamberSchedule() { }

    public ChamberSchedule(Guid tenantId, Guid doctorId, Guid chamberId, DayOfWeek day, TimeOnly startTime, int durationMinutes, int maxPatients)
    {
        TenantId = tenantId;
        DoctorId = doctorId;
        ChamberId = chamberId;
        Day = day;
        StartTime = startTime;
        DurationMinutes = durationMinutes;
        MaxPatients = maxPatients;
        IsActive = true;
    }

    public Guid TenantId { get; private set; }
    public Guid DoctorId { get; private set; }
    public Guid ChamberId { get; private set; }
    public DayOfWeek Day { get; private set; }
    public TimeOnly StartTime { get; private set; }
    public int DurationMinutes { get; private set; }
    public int MaxPatients { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>Stops opening new sessions; sessions already opened are kept.</summary>
    public void Deactivate() => IsActive = false;
}

/// <summary>Turns a weekly schedule into concrete session start times in the chamber's time zone.</summary>
public static class ScheduleCalendar
{
    /// <summary>Start instants (UTC) of the schedule's sittings on local days [fromLocal, fromLocal + days).</summary>
    public static IEnumerable<DateTimeOffset> Occurrences(DayOfWeek day, TimeOnly startTime, DateOnly fromLocal, int days, TimeZoneInfo zone)
    {
        for (var i = 0; i < days; i++)
        {
            var date = fromLocal.AddDays(i);
            if (date.DayOfWeek != day)
            {
                continue;
            }

            var local = date.ToDateTime(startTime);
            yield return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
        }
    }
}
