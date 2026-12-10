using ChamberQ.Application.Admin;

namespace ChamberQ.Domain.Tests;

public sealed class ReportMathTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Wait_counts_from_the_doctor_starting_not_from_an_early_booking()
    {
        var bookedHoursEarlier = Start.AddHours(-5);

        ReportMath.WaitMinutes(bookedHoursEarlier, Start, Start.AddMinutes(25)).ShouldBe(25);
        ReportMath.WaitMinutes(Start.AddMinutes(10), Start, Start.AddMinutes(25)).ShouldBe(15); // walked in after the start
        ReportMath.WaitMinutes(Start, null, Start.AddMinutes(5)).ShouldBeNull();               // session never started
        ReportMath.WaitMinutes(Start, Start, null).ShouldBeNull();                               // never called
    }

    [Fact]
    public void Percentiles_use_the_nearest_rank()
    {
        double[] values = [4, 1, 3, 2, 10, 6, 5, 8, 7, 9];

        ReportMath.Percentile(values, 50).ShouldBe(5);
        ReportMath.Percentile(values, 90).ShouldBe(9);
        ReportMath.Percentile([], 50).ShouldBeNull();
        ReportMath.Average(values).ShouldBe(5.5);
    }

    [Fact]
    public void No_show_rate_is_a_share_of_expected_patients()
    {
        ReportMath.NoShowRate(seen: 18, noShows: 2).ShouldBe(10);
        ReportMath.NoShowRate(0, 0).ShouldBeNull();
    }

    [Fact]
    public void Phones_are_masked_for_screens_and_exports() =>
        ReportMath.MaskPhone("+8801712345678").ShouldBe("+88017*****678");

    [Fact]
    public void Report_periods_are_limited_to_a_year_and_must_run_forwards()
    {
        var day = new DateOnly(2026, 12, 1);

        new ReportFilter(day, day, null, null).Problem().ShouldBeNull();
        new ReportFilter(day, day.AddDays(-1), null, null).Problem().ShouldNotBeNull();
        new ReportFilter(day, day.AddDays(400), null, null).Problem().ShouldNotBeNull();
    }

    [Fact]
    public void Local_days_convert_to_utc_boundaries()
    {
        var dhaka = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dhaka");
        var day = new DateOnly(2026, 12, 2);

        var (start, end) = TenantCalendar.UtcRange(day, day, dhaka);

        start.ShouldBe(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero)); // midnight in Dhaka (UTC+6)
        end.ShouldBe(start.AddDays(1));
        start.Offset.ShouldBe(TimeSpan.Zero);
    }
}

public sealed class CsvTests
{
    [Theory]
    [InlineData("=HYPERLINK(\"http://x\")", "\"'=HYPERLINK(\"\"http://x\"\")\"")] // formula neutralised, then quoted
    [InlineData("+880171", "'+880171")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("Rahim, Uddin", "\"Rahim, Uddin\"")]
    [InlineData("plain", "plain")]
    public void Text_cells_cannot_become_spreadsheet_formulas(string input, string expected) =>
        Csv.Cell(input).ShouldBe(expected);

    [Fact]
    public void Numbers_stay_numbers_even_when_negative()
    {
        Csv.Cell(-3.5).ShouldBe("-3.5");
        Csv.Cell(42).ShouldBe("42");
        Csv.Cell(null).ShouldBe(string.Empty);
    }
}
