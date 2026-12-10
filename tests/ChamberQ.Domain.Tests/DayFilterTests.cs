using ChamberQ.Application.Doctors;

namespace ChamberQ.Domain.Tests;

/// <summary>The patient's "when" filter on the doctor search: any day, today, tomorrow or a picked date.</summary>
public sealed class DayFilterTests
{
    private static readonly TimeZoneInfo Dhaka = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dhaka");

    // 2027-03-10 01:30 in Dhaka is still 2027-03-09 in UTC.
    private static readonly DateTimeOffset EarlyMorningDhaka = new(2027, 3, 9, 19, 30, 0, TimeSpan.Zero);

    private static DateTimeOffset DhakaTime(int day, int hour) => new(2027, 3, day, hour, 0, 0, TimeSpan.FromHours(6));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("any")]
    [InlineData("Any")]
    public void Any_day_means_no_filter(string? when)
    {
        var parsed = DayFilter.Parse(when);

        parsed.IsSuccess.ShouldBeTrue();
        parsed.Value.ShouldBeNull();
    }

    [Theory]
    [InlineData("week")]
    [InlineData("10/03/2027")]
    [InlineData("2027-02-30")]
    [InlineData("<script>")]
    public void Anything_else_is_refused(string when) => DayFilter.Parse(when).IsSuccess.ShouldBeFalse();

    [Fact]
    public void Today_follows_the_chamber_calendar_not_utc()
    {
        var today = DayFilter.Parse("today").Value!.Value;

        today.Matches(DhakaTime(10, 17), EarlyMorningDhaka, Dhaka).ShouldBeTrue();
        today.Matches(DhakaTime(9, 17), EarlyMorningDhaka, Dhaka).ShouldBeFalse();
    }

    [Fact]
    public void Tomorrow_is_the_next_local_day_only()
    {
        var tomorrow = DayFilter.Parse("tomorrow").Value!.Value;

        tomorrow.Matches(DhakaTime(11, 9), EarlyMorningDhaka, Dhaka).ShouldBeTrue();
        tomorrow.Matches(DhakaTime(10, 20), EarlyMorningDhaka, Dhaka).ShouldBeFalse();
        tomorrow.Matches(DhakaTime(12, 9), EarlyMorningDhaka, Dhaka).ShouldBeFalse();
    }

    [Fact]
    public void A_picked_date_matches_sessions_starting_that_local_day()
    {
        var picked = DayFilter.Parse("2027-03-14").Value!.Value;

        picked.Matches(DhakaTime(14, 0), EarlyMorningDhaka, Dhaka).ShouldBeTrue();   // just after local midnight
        picked.Matches(DhakaTime(14, 23), EarlyMorningDhaka, Dhaka).ShouldBeTrue();
        picked.Matches(DhakaTime(15, 0), EarlyMorningDhaka, Dhaka).ShouldBeFalse();
    }
}
