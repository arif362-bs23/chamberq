using System.Globalization;
using System.Text;
using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Admin;

/// <summary>Pure calculations behind the reports, kept separate so they are unit-tested on their own.</summary>
public static class ReportMath
{
    /// <summary>Minutes waited: from when the doctor started (or from booking, if later) until called.</summary>
    public static double? WaitMinutes(DateTimeOffset bookedAt, DateTimeOffset? startedAt, DateTimeOffset? calledAt)
    {
        if (calledAt is null || startedAt is null)
        {
            return null;
        }

        var from = bookedAt > startedAt.Value ? bookedAt : startedAt.Value;
        var minutes = (calledAt.Value - from).TotalMinutes;
        return minutes >= 0 ? minutes : null;
    }

    public static double? Average(IReadOnlyCollection<double> values) =>
        values.Count == 0 ? null : Math.Round(values.Average(), 1);

    /// <summary>Nearest-rank percentile (0–100). The median is the 50th.</summary>
    public static double? Percentile(IReadOnlyCollection<double> values, double percentile)
    {
        if (values.Count == 0)
        {
            return null;
        }

        var sorted = values.Order().ToArray();
        var rank = (int)Math.Ceiling(percentile / 100.0 * sorted.Length);
        return Math.Round(sorted[Math.Clamp(rank - 1, 0, sorted.Length - 1)], 1);
    }

    /// <summary>No-shows as a share of patients who were expected (seen + no-show), in percent.</summary>
    public static double? NoShowRate(int seen, int noShows) =>
        seen + noShows == 0 ? null : Math.Round(100.0 * noShows / (seen + noShows), 1);

    /// <summary>Masks a phone for screens and exports: +88017*****678.</summary>
    public static string? MaskPhone(string? phone) =>
        phone is null ? null : phone.Length <= 7 ? "***" : $"{phone[..6]}*****{phone[^3..]}";
}

/// <summary>
/// The organisation's calendar: reports count local days (Dhaka by default), while the database stores
/// UTC. Every conversion between the two lives here.
/// </summary>
public sealed class TenantCalendar(IAppDbContext db)
{
    public async Task<TimeZoneInfo> ZoneAsync(CancellationToken ct)
    {
        var zoneId = await db.Chambers.OrderBy(c => c.Name).Select(c => c.TimeZone).FirstOrDefaultAsync(ct) ?? "Asia/Dhaka";
        return TimeZoneInfo.FindSystemTimeZoneById(zoneId);
    }

    /// <summary>[start of <paramref name="from"/>, start of the day after <paramref name="to"/>) as UTC instants.</summary>
    public static (DateTimeOffset Start, DateTimeOffset End) UtcRange(DateOnly from, DateOnly to, TimeZoneInfo zone) =>
        (StartOf(from, zone), StartOf(to.AddDays(1), zone));

    public static DateOnly LocalDay(DateTimeOffset at, TimeZoneInfo zone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

    public static DateTimeOffset Local(DateTimeOffset at, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(at, zone);

    private static DateTimeOffset StartOf(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }
}

/// <summary>
/// CSV for spreadsheets. Text that starts with = + - @ is prefixed with ' so Excel never runs it as a
/// formula (CSV injection); numbers are written as numbers.
/// </summary>
public static class Csv
{
    public static string Build(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<object?>> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', header.Select(h => Cell(h))));
        foreach (var row in rows)
        {
            sb.AppendLine(string.Join(',', row.Select(Cell)));
        }

        return sb.ToString();
    }

    public static string Cell(object? value)
    {
        var text = value switch
        {
            null => string.Empty,
            string s => GuardFormula(s),
            DateTimeOffset d => d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            double d => d.ToString("0.##", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => GuardFormula(value.ToString() ?? string.Empty),
        };

        return text.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : text;
    }

    private static string GuardFormula(string s) => s.Length > 0 && "=+-@\t\r".Contains(s[0], StringComparison.Ordinal) ? "'" + s : s;
}

/// <summary>The filter every report shares: a local date range, optionally one doctor or one chamber.</summary>
public sealed record ReportFilter(DateOnly From, DateOnly To, Guid? DoctorId, Guid? ChamberId)
{
    public const int MaxDays = 366;

    public Error? Problem() =>
        To < From ? Error.Validation("report.range", "The end date must be on or after the start date.")
        : To.DayNumber - From.DayNumber >= MaxDays ? Error.Validation("report.range", "Choose a period of one year or less.")
        : null;
}
